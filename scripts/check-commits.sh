#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <base>   Checks the commits that HEAD adds to <base>." >&2
  exit 2
fi

types='feat|fix|perf|docs|test|refactor|style|build|ci|chore|revert'
subject_pattern="^($types)(\([a-z0-9./_-]+\))?!?: [^[:space:]]"

commits="$(git log --no-merges --format='%h %s' "$1..HEAD")"
invalid=0
while read -r hash subject; do
  if [[ -n "$hash" && ! "$subject" =~ $subject_pattern ]]; then
    echo "$hash is not a Conventional Commit: $subject" >&2
    invalid=1
  fi
done <<<"$commits"

if (( invalid )); then
  echo "Use a subject such as 'fix: copy the requested downloads'. Allowed types: ${types//|/, }." >&2
fi
exit "$invalid"
