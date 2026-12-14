#!/bin/bash
# Native Apple file, image and movie handling against isolated synthetic fixtures.
set -euo pipefail
cd "$(dirname "$0")/.."
work="$(mktemp -d)"
trap 'rm -rf -- "$work"' EXIT
app=mobile/DeskBoxMobile/DeskBoxMobile
swiftc "$app/Models.swift" "$app/OfflineStore.swift" "$app/IncidentMediaLibrary.swift" \
  "$app/IncidentEditingSession.swift" tools/mobile-incident-media-check.swift -o "$work/check"
"$work/check"
