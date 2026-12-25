#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repository_root="$(cd "$script_dir/.." && pwd)"
integration_directory="$repository_root/tests/EmbyDownloadsSync.EmbyIntegration"
compose_file="$integration_directory/compose.yml"
deployable_plugin="$repository_root/src/EmbyDownloadsSync.Plugin/bin/Release/netstandard2.0/deploy/EmbyDownloadsSync.dll"

usage() {
  cat <<'USAGE'
Usage: ./scripts/emby-local.sh {up|test|logs|status|down}

  up      Build the plugin and start Emby. Server state is kept in .state/config.
  test    Build the plugin, start Emby with empty state in .state/test, and verify it end to end.
  logs    Follow the server log.
  status  Show the container.
  down    Stop and remove the container.

Environment:
  EMBY_TEST_ENGINE   docker or podman (default: docker when usable, otherwise podman)
  EMBY_TEST_PORT     Local port (default: 18097)
  EMBY_TEST_PUID     Container user ID (default: yours, or 0 for podman, which maps to yours)
  EMBY_TEST_PGID     Container group ID (default: as above)
USAGE
}

select_engine() {
  if docker info >/dev/null 2>&1; then echo docker
  elif command -v podman >/dev/null; then echo podman
  else
    echo "Neither docker nor podman is usable." >&2
    return 1
  fi
}

configure() {
  local default_uid default_gid
  engine="${EMBY_TEST_ENGINE:-$(select_engine)}"
  if [[ "$engine" == podman ]]; then
    default_uid=0
    default_gid=0
  else
    default_uid="$(id -u)"
    default_gid="$(id -g)"
  fi
  export EMBY_TEST_PUID="${EMBY_TEST_PUID:-$default_uid}"
  export EMBY_TEST_PGID="${EMBY_TEST_PGID:-$default_gid}"
  export EMBY_TEST_PORT="${EMBY_TEST_PORT:-18097}"
  export EMBY_TEST_CONFIG="$integration_directory/.state/config"
}

compose() { "$engine" compose --file "$compose_file" "$@"; }

start_emby() {
  dotnet build "$repository_root/EmbyDownloadsSync.sln" --configuration Release --no-restore --disable-build-servers --maxcpucount:1
  if [[ ! -f "$deployable_plugin" ]]; then
    echo "The merged plugin is missing. Run dotnet restore first." >&2
    return 1
  fi
  mkdir -p "$EMBY_TEST_CONFIG/plugins"
  cp "$deployable_plugin" "$EMBY_TEST_CONFIG/plugins/EmbyDownloadsSync.dll"
  compose up --detach --force-recreate emby
}

wait_for_startup() {
  local deadline=$((SECONDS + 120))
  local container_id startup_logs
  while (( SECONDS < deadline )); do
    container_id="$(compose ps --quiet emby)"
    if [[ -z "$container_id" ]]; then
      echo "The Emby integration container stopped before startup completed." >&2
      return 1
    fi
    startup_logs="$(compose logs --no-color emby 2>&1)"
    if grep -Eiq "DllNotFoundException|TypeInitializationException|ReflectionTypeLoadException|Error Main: Error in appHost.Init" <<<"$startup_logs"; then
      echo "Emby could not load the plugin." >&2
      return 1
    fi
    if grep -Fq "Entry point completed: EmbyDownloadsSync" <<<"$startup_logs" &&
      curl --fail --silent --output /dev/null "http://127.0.0.1:$EMBY_TEST_PORT/emby/System/Info/Public"; then
      return 0
    fi
    sleep 2
  done
  echo "Timed out waiting for Emby to load EmbyDownloadsSync." >&2
  return 1
}

run_test() {
  EMBY_TEST_CONFIG="$integration_directory/.state/test"
  rm -rf "$EMBY_TEST_CONFIG"
  start_emby
  if ! wait_for_startup || ! "$integration_directory/verify.sh" "http://127.0.0.1:$EMBY_TEST_PORT/emby" "$EMBY_TEST_CONFIG"; then
    compose logs --no-color emby >&2
    return 1
  fi
}

command="${1:-help}"
case "$command" in
  help|-h|--help) usage; exit 0 ;;
  up|test|logs|status|down) configure ;;
  *) echo "Unknown command: $command" >&2; usage >&2; exit 2 ;;
esac
case "$command" in
  up) start_emby ;;
  test) run_test ;;
  logs) compose logs --follow emby ;;
  status) compose ps ;;
  down) compose down ;;
esac
