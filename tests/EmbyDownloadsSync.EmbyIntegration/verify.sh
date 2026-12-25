#!/usr/bin/env bash
# Verifies the plugin against a freshly started, empty Emby server.
# Usage: verify.sh <api-base-url> <host-path-of-/config>
set -euo pipefail

base_url="$1"
config_directory="$2"
token=""

fail() {
  echo "FAILED: $*" >&2
  exit 1
}

request() {
  local method="$1" path="$2" body="${3:-}"
  local arguments=(--silent --show-error --fail-with-body --request "$method" --header "X-Emby-Token: $token") response
  if [[ -n "$body" ]]; then arguments+=(--header "Content-Type: application/json" --data "$body"); fi
  response="$(curl "${arguments[@]}" "$base_url$path")" || fail "$method $path: $response"
  printf '%s\n' "$response"
}

expect() {
  local description="$1" actual="$2" expected="$3"
  [[ "$actual" == "$expected" ]] || fail "$description: expected '$expected', got '$actual'"
  echo "ok: $description"
}

sign_in() {
  curl --silent --show-error --fail-with-body --request POST "$base_url/Users/AuthenticateByName" \
    --header "X-Emby-Authorization: MediaBrowser Client=\"Integration\", Device=\"$1\", DeviceId=\"$1-id\", Version=\"1.0\"" \
    --header "Content-Type: application/json" --data "{\"Username\":\"${2:-tester}\",\"Pw\":\"\"}" | jq --raw-output .AccessToken
}

add_device() {
  local token
  token="$(sign_in "$1")"
  request POST /Sessions/Capabilities/Full '{"PlayableMediaTypes":["Video"],"SupportsSync":true}' >/dev/null
}

describe_jobs() {
  request GET /Sync/Jobs | jq --compact-output --arg device "$1" \
    '[.Items[] | select(.TargetId == $device) | [.Category, .ParentId, .RequestedItemIds, .Quality, .SyncNewContent]] | sort'
}

# Emby requires a page to be open before it accepts commands.
open_page() { request GET "/UI/View?PageId=43b82f:$1&ClientLocale=en-us" | jq .EditObjectContainer.Object; }

# The web client sends a list row's ID as ItemId and the whole form as Data.
send_command() {
  local page="$1" command="$2" item_id="$3" form="$4"
  request POST /UI/Command "$(jq --null-input --arg page "43b82f:$page" --arg command "$command" --arg item "$item_id" --arg form "$form" \
    '{PageId: $page, CommandId: $command, ItemId: $item, Data: $form, ClientLocale: "en-us"}')" | jq .EditObjectContainer.Object
}

movie_count() { request GET "/Items?Recursive=true&IncludeItemTypes=Movie" | jq '.Items | length'; }

verify_authentication() {
  local path status
  for path in Routes Devices Runs; do
    status="$(curl --silent --output /dev/null --write-out '%{http_code}' "$base_url/EmbyDownloadsSync/$path")"
    expect "GET $path requires authentication" "$status" 401
  done
}

# The settings page contains the administrator API key.
verify_page_access() {
  local page status user_token
  request POST /Users/New '{"Name":"guest"}' >/dev/null
  user_token="$(sign_in guest guest)"
  for page in Settings Dashboard; do
    status="$(curl --silent --output /dev/null --write-out '%{http_code}' --header "X-Emby-Token: $user_token" \
      "$base_url/UI/View?PageId=43b82f:EmbyDownloadsSync$page&ClientLocale=en-us")"
    expect "the $page page is closed to other users" "$status" 403
  done
}

prepare_server() {
  local movie deadline=$((SECONDS + 60))
  request POST /Startup/Configuration '{"UICulture":"en-US","MetadataCountryCode":"US","PreferredMetadataLanguage":"en"}' >/dev/null
  request POST /Startup/User '{"Name":"tester","Password":""}' >/dev/null
  request POST /Startup/Complete >/dev/null
  token="$(sign_in admin)"

  # Emby lists media files it cannot decode, so placeholders are enough to request downloads.
  mkdir -p "$config_directory/media"
  for movie in Alpha Beta; do echo placeholder >"$config_directory/media/$movie (2020).mp4"; done
  request POST /Library/VirtualFolders \
    '{"Name":"Movies","CollectionType":"movies","RefreshLibrary":true,"Paths":["/config/media"],"LibraryOptions":{"PathInfos":[{"Path":"/config/media"}]}}' >/dev/null
  until [[ "$(movie_count)" == 2 ]]; do
    (( SECONDS < deadline )) || fail "Emby did not index the media library"
    sleep 1
  done

  add_device phone
  add_device tablet
}

create_source_jobs() {
  local user_id library_id movie_ids
  user_id="$(request GET /Users | jq --raw-output '.[0].Id')"
  library_id="$(request GET /Library/VirtualFolders | jq --raw-output '.[0].ItemId')"
  movie_ids="$(request GET "/Items?Recursive=true&IncludeItemTypes=Movie" | jq --raw-output '[.Items[].Id] | join(",")')"
  request POST /Sync/Jobs "{\"TargetId\":\"phone-id\",\"UserId\":\"$user_id\",\"ItemIds\":\"$movie_ids\",\"Quality\":\"original\"}" >/dev/null
  request POST /Sync/Jobs "{\"TargetId\":\"phone-id\",\"UserId\":\"$user_id\",\"Category\":\"Latest\",\"ParentId\":\"$library_id\",\"Quality\":\"4000000\"}" >/dev/null
  request POST /Sync/Jobs "{\"TargetId\":\"phone-id\",\"UserId\":\"$user_id\",\"Category\":\"NextUp\",\"Quality\":\"4000000\"}" >/dev/null
  expect "source jobs exist" "$(describe_jobs phone-id | jq length)" 4
}

configure_plugin() {
  local api_key form
  request POST "/Auth/Keys?App=integration" >/dev/null
  api_key="$(request GET /Auth/Keys | jq --raw-output '.Items[] | select(.AppName == "integration") | .AccessToken')"
  form="$(open_page EmbyDownloadsSyncSettings | jq --arg key "$api_key" '.ApiKey = $key | .DryRun = false')"
  send_command EmbyDownloadsSyncSettings PageSave "" "$form" >/dev/null
  request POST /EmbyDownloadsSync/Routes \
    '{"Route":{"Id":"copy","Name":"Phone to tablet","SourceDeviceIds":["phone-id"],"TargetDeviceIds":["tablet-id"]}}' >/dev/null
}

verify_copy() {
  expect "devices are discovered" "$(request GET /EmbyDownloadsSync/Devices | jq --raw-output '[.[].Id] | sort | join(",")')" "phone-id,tablet-id"
  expect "a preview plans every job" "$(request POST /EmbyDownloadsSync/Preview '{}' | jq .PlannedCreates)" 4
  expect "a preview creates nothing" "$(describe_jobs tablet-id)" "[]"
  expect "a run creates every job" "$(request POST /EmbyDownloadsSync/Runs '{"RouteId":"copy"}' | jq .Created)" 4
  expect "copies match their source" "$(describe_jobs tablet-id)" "$(describe_jobs phone-id)"
  expect "a repeated run creates nothing" "$(request POST /EmbyDownloadsSync/Runs '{}' | jq .Created)" 0
}

delete_job() {
  local job_id
  job_id="$(request GET /Sync/Jobs | jq --arg device "$1" --argjson item "$2" \
    '.Items[] | select(.TargetId == $device and .RequestedItemIds == [$item]) | .Id')"
  request DELETE "/Sync/Jobs/$job_id" >/dev/null
}

verify_deleted_copies() {
  local route movie_id user_id
  movie_id="$(request GET "/Items?Recursive=true&IncludeItemTypes=Movie" | jq --raw-output '.Items[0].Id')"
  user_id="$(request GET /Users | jq --raw-output '.[] | select(.Name == "tester") | .Id')"

  delete_job tablet-id "$movie_id"
  expect "a deleted copy returns by default" "$(request POST /EmbyDownloadsSync/Runs '{}' | jq .Created)" 1

  route="$(request GET /EmbyDownloadsSync/Routes | jq '{Route: (.Routes[0] | .RecreateDeleted = false)}')"
  request POST /EmbyDownloadsSync/Routes "$route" >/dev/null
  delete_job tablet-id "$movie_id"
  expect "a deleted copy stays away when the route says so" "$(request POST /EmbyDownloadsSync/Runs '{}' | jq .Created)" 0

  delete_job phone-id "$movie_id"
  sleep 1 # Emby stores creation times in whole seconds.
  request POST /Sync/Jobs "{\"TargetId\":\"phone-id\",\"UserId\":\"$user_id\",\"ItemIds\":\"$movie_id\",\"Quality\":\"original\"}" >/dev/null
  expect "a new request is copied again" "$(request POST /EmbyDownloadsSync/Runs '{}' | jq .Created)" 1
}

verify_dashboard() {
  local form
  expect "the Plugins page opens the settings" "$(request GET /web/ConfigurationPages |
    jq --raw-output '[.[] | select(.PluginId == "43b82f97-e44d-4bc0-b8ba-6e7545b22d87")][0].Name')" EmbyDownloadsSyncSettings
  form="$(send_command EmbyDownloadsSyncDashboard SelectRoute copy "$(open_page EmbyDownloadsSyncDashboard)")"
  expect "the dashboard opens a route" "$(jq --raw-output .RouteName <<<"$form")" "Phone to tablet"
  send_command EmbyDownloadsSyncDashboard DeleteRoute "" "$form" >/dev/null
  expect "the dashboard deletes a route" "$(request GET /EmbyDownloadsSync/Routes | jq '.Routes | length')" 0
}

verify_authentication
prepare_server
create_source_jobs
configure_plugin
verify_page_access
verify_copy
verify_deleted_copies
verify_dashboard
echo "Emby loaded the plugin and copied downloads correctly."
