#!/usr/bin/env bash
# Prunes old GHCR container image versions.
#
# Keeps the newest KEEP tagged versions of each package (plus anything tagged `latest`) and every
# manifest those versions reference. Images pushed by buildx with provenance enabled are an index
# whose platform image and attestation manifests appear as separate *untagged* versions, so pruning
# by tag or by count alone would delete the content behind tags still in use.
#
# Usage: OWNER=<user> GH_TOKEN=<token> [KEEP=10] [DRY_RUN=true] prune-ghcr.sh <package>...
# Versions younger than MIN_AGE_HOURS are never deleted, so a push in progress is left alone.
# Deletions stop at MAX_DELETES per run to stay within the GITHUB_TOKEN rate limit.
set -euo pipefail

: "${GH_TOKEN:?GH_TOKEN must be set}"
: "${OWNER:?OWNER must be set}"
KEEP="${KEEP:-10}"
DRY_RUN="${DRY_RUN:-true}"
MAX_DELETES="${MAX_DELETES:-900}"
MIN_AGE_HOURS="${MIN_AGE_HOURS:-24}"

MANIFEST_TYPES='application/vnd.oci.image.index.v1+json,application/vnd.oci.image.manifest.v1+json,application/vnd.docker.distribution.manifest.list.v2+json,application/vnd.docker.distribution.manifest.v2+json'
deleted=0

for package in "$@"; do
  versions=$(gh api --paginate "/users/$OWNER/packages/container/$package/versions?per_page=100" \
    --jq '.[] | {id, name, created_at, tags: .metadata.container.tags}' | jq -s 'sort_by(.created_at)')

  kept_tagged=$(jq -r --argjson keep "$KEEP" '
    [.[] | select(.tags | length > 0)] | reverse
    | (.[:$keep] + map(select(.tags | index("latest")))) | unique_by(.name) | .[].name' <<<"$versions")
  if [ -z "$kept_tagged" ]; then
    echo "$package: no tagged versions found, skipping"
    continue
  fi

  registry_token=$(curl -fsS -u "$OWNER:$GH_TOKEN" \
    "https://ghcr.io/token?scope=repository:$OWNER/$package:pull&service=ghcr.io" | jq -r .token)
  keep_digests="$kept_tagged"
  for digest in $kept_tagged; do
    referenced=$(curl -fsS -H "Authorization: Bearer $registry_token" -H "Accept: $MANIFEST_TYPES" \
      "https://ghcr.io/v2/$OWNER/$package/manifests/$digest" | jq -r '.manifests[]?.digest')
    keep_digests+=$'\n'"$referenced"
  done

  to_delete=$(jq -r --arg keep "$keep_digests" --argjson min_age "$((MIN_AGE_HOURS * 3600))" '
    ($keep | split("\n")) as $keep_list
    | .[]
    | select(.name | IN($keep_list[]) | not)
    | select((.created_at | fromdateiso8601) < (now - $min_age))
    | "\(.id) \(.name) \(.created_at) \(.tags | join(","))"' <<<"$versions")

  total=$(jq length <<<"$versions")
  kept=$(grep -c . <<<"$keep_digests" || true)
  candidates=$(grep -c . <<<"$to_delete" || true)
  echo "$package: $total versions, keeping $kept, deleting $candidates"
  echo "$package: keeping tags $(jq -r --arg keep "$kept_tagged" '($keep | split("\n")) as $k | [.[] | select(.name | IN($k[])) | .tags[]] | join(" ")' <<<"$versions")"

  while read -r id name created tags; do
    [ -n "$id" ] || continue
    if [ "$DRY_RUN" = "true" ]; then
      echo "  would delete $id $name $created ${tags:-<untagged>}"
      continue
    fi
    if [ "$deleted" -ge "$MAX_DELETES" ]; then
      echo "Reached MAX_DELETES ($MAX_DELETES); run again to continue."
      exit 0
    fi
    gh api -X DELETE "/users/$OWNER/packages/container/$package/versions/$id" --silent
    deleted=$((deleted + 1))
  done <<<"$to_delete"
done

echo "Deleted $deleted versions."
