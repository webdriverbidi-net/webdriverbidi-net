#!/bin/bash
# Downloads the latest published chromium-bidi package from the npm registry and refreshes the
# vendored mapper tab source, its license, and the version they came from in
# third_party/chromium-bidi-mapper.
#
# Usage:
#   update-chromium-bidi.sh [-h|--help]
#
# Exit codes:
#   0 — the vendored mapperTab.js, LICENSE, and VERSION were updated
#   1 — the download, extraction, or copy failed
#   2 — a required tool is missing

set -euo pipefail

case "${1:-}" in
  -h|--help)
    awk 'NR > 1 { if (!/^#/) exit; sub(/^# ?/, ""); print }' "$0"
    exit 0
    ;;
  "") ;;
  *)
    echo "ERROR: Unknown argument: $1" >&2
    exit 2
    ;;
esac

# Check every external tool up front, so a missing one is reported by name instead of surfacing as a
# confusing failure part-way through the pipeline.
for tool in curl jq tar; do
  if ! command -v "$tool" > /dev/null 2>&1; then
    echo "ERROR: required tool not found on PATH: $tool" >&2
    exit 2
  fi
done

repo_root=$(cd "$(dirname "$0")/.." && pwd)
destination_dir="$repo_root/third_party/chromium-bidi-mapper"
destination="$destination_dir/mapperTab.js"
license_destination="$destination_dir/LICENSE"
version_destination="$destination_dir/VERSION"

# Extract into a temporary directory that is removed however this script exits, rather than into a
# fixed .chromium-bidi directory in the working directory that a failure would leave behind.
work_dir=$(mktemp -d)
trap 'rm -rf "$work_dir"' EXIT

echo "Resolving the latest chromium-bidi release..."
if ! release=$(curl -fsSL "https://registry.npmjs.org/chromium-bidi/latest"); then
  echo "ERROR: the latest chromium-bidi release could not be read from the npm registry." >&2
  exit 1
fi

if ! tarball_url=$(jq -r '.dist.tarball' <<< "$release") || ! version=$(jq -r '.version' <<< "$release"); then
  echo "ERROR: the registry response was not valid JSON." >&2
  exit 1
fi

if [ -z "$tarball_url" ] || [ "$tarball_url" = "null" ] || [ -z "$version" ] || [ "$version" = "null" ]; then
  echo "ERROR: the registry response did not contain a tarball URL and a version." >&2
  exit 1
fi

echo "Downloading $tarball_url"
if ! curl -fsSL "$tarball_url" | tar -xz -C "$work_dir"; then
  echo "ERROR: the package could not be downloaded and extracted." >&2
  exit 1
fi

source_file="$work_dir/package/out/Default/gen/src/mapperTab.js"
if [ ! -f "$source_file" ]; then
  echo "ERROR: mapperTab.js was not found in the package at the expected path:" >&2
  echo "       package/out/Default/gen/src/mapperTab.js" >&2
  echo "       The package layout may have changed; this script needs updating." >&2
  exit 1
fi

# The mapper is redistributed inside this project's assembly, so its license must travel with it.
# Both files are checked before either is copied, so a changed package layout never leaves the
# vendored script updated without the license that covers it.
license_file="$work_dir/package/LICENSE"
if [ ! -f "$license_file" ]; then
  echo "ERROR: LICENSE was not found in the package at the expected path:" >&2
  echo "       package/LICENSE" >&2
  echo "       The package layout may have changed; this script needs updating." >&2
  exit 1
fi

cp "$source_file" "$destination"
echo "Updated $destination"
cp "$license_file" "$license_destination"
echo "Updated $license_destination"
printf '%s\n' "$version" > "$version_destination"
echo "Updated $version_destination ($version)"
