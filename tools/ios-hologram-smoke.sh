#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="${1:?Output directory required}"
MODE="${2:-all}"
mkdir -p "$OUT"
WORK="$(mktemp -d "${TMPDIR:-/tmp}/deskbox-simulator.XXXXXX")"
xcodebuild -project "$ROOT/mobile/DeskBoxMobile/DeskBoxMobile.xcodeproj" \
  -scheme DeskBoxMobile -configuration Debug -sdk iphonesimulator \
  -destination 'generic/platform=iOS Simulator' -derivedDataPath "$WORK/derived" \
  CODE_SIGNING_ALLOWED=NO SWIFT_ACTIVE_COMPILATION_CONDITIONS=DEBUG build-for-testing > "$OUT/simulator-build.log" 2>&1 || { tail -100 "$OUT/simulator-build.log"; exit 1; }
APP="$WORK/derived/Build/Products/Debug-iphonesimulator/DeskBoxMobile.app"
xcrun simctl list runtimes --json > "$WORK/runtimes.json"
xcrun simctl list devicetypes --json > "$WORK/types.json"
python3 - "$WORK" <<'PY'
import json,sys,pathlib
p=pathlib.Path(sys.argv[1]);r=json.loads((p/'runtimes.json').read_text())['runtimes']
r=sorted((x for x in r if x.get('isAvailable') and '.iOS-' in x['identifier']),key=lambda x:tuple(map(int,x['version'].split('.'))))
assert r,'No iOS simulator runtime installed'
t=json.loads((p/'types.json').read_text())['devicetypes']
def device(names):
 for name in names:
  for x in t:
   if x['name']==name:return x['identifier']
 raise RuntimeError('Required iPhone device type unavailable')
(p/'runtime').write_text(r[-1]['identifier'])
(p/'main-type').write_text(device(['iPhone 17 Pro','iPhone 16 Pro','iPhone 15 Pro']))
(p/'small-type').write_text(device(['iPhone SE (3rd generation)','iPhone 16e','iPhone 16']))
PY
DEVICES=()
cleanup() { for device in "${DEVICES[@]}"; do xcrun simctl shutdown "$device" >/dev/null 2>&1 || true; xcrun simctl delete "$device" >/dev/null 2>&1 || true; done; }
trap cleanup EXIT
incident_status=0
for label in main small; do
  echo "Simulator $label: $(cat "$WORK/$label-type") $(cat "$WORK/runtime")"
  device="$(xcrun simctl create "DeskBox-QA-$label" "$(cat "$WORK/$label-type")" "$(cat "$WORK/runtime")")"
  DEVICES+=("$device")
  xcrun simctl boot "$device"
  xcrun simctl bootstatus "$device" -b
  xcrun simctl status_bar "$device" override --time '9:41' --dataNetwork wifi --wifiMode active --wifiBars 3 --batteryState charged --batteryLevel 100
  xcrun simctl install "$device" "$APP"
  if [ "$MODE" = "--incidents" ]; then
    # Only a newly created, disposable simulator gets synthetic camera files.
    xcrun simctl addmedia "$device" "$ROOT/assets/engineering-factory.png" "$ROOT/tools/fixtures/incident-test.mp4"
    xcrun simctl spawn "$device" launchctl setenv DESKBOX_INCIDENT_QA "$device"
    status=0
    xcodebuild -project "$ROOT/mobile/DeskBoxMobile/DeskBoxMobile.xcodeproj" -scheme DeskBoxMobile -configuration Debug \
      -destination "platform=iOS Simulator,id=$device" -derivedDataPath "$WORK/derived" \
      -only-testing:DeskBoxMobileUITests/MobileFlowTests/testIncidentMediaFromPhotos -parallel-testing-enabled NO -collect-test-diagnostics never \
      -resultBundlePath "$OUT/$label-flows.xcresult" CODE_SIGNING_ALLOWED=NO test-without-building > "$OUT/$label-flows.log" 2>&1 || status=$?
    xcrun xcresulttool export attachments --path "$OUT/$label-flows.xcresult" --output-path "$OUT/$label-screens" || true
    tail -90 "$OUT/$label-flows.log"
    if [ "$status" -ne 0 ]; then
      # Preserve the failure and still collect diagnostics for the other screen size.
      incident_status=$status
      xcrun simctl spawn "$device" log show --last 2m --style compact \
        --predicate '(process == "DeskBoxMobile" OR process CONTAINS "DocumentManager" OR process == "fileproviderd") AND (messageType == error OR messageType == fault)' \
        2>/dev/null | tail -40 || true
      xcrun simctl shutdown "$device"
      continue
    fi
    grep -q 'PASS native incident photo and video round trip' "$OUT/$label-flows.log"
    # Inspect only the just-created simulator's synthetic project. The test report
    # contains hashes and sizes, never the contents of a device's photo library.
    data="$(xcrun simctl get_app_container "$device" com.deskbox.mobile data)"
    python3 - "$data" "$ROOT" "$OUT/$label-inventory.json" <<'PY'
import hashlib, json, pathlib, sys
data, repo, receipt = map(pathlib.Path, sys.argv[1:])
def digest(value): return hashlib.sha256(value).hexdigest()
base = data / 'Library' / 'Application Support' / 'IncidentMedia-v1'
expected = base / digest(b'qa-project') / digest(b'qa-incident')
indexes = list(base.rglob('index.json'))
assert len(indexes) == 1 and indexes[0].parent.parent == expected, 'wrong project or event'
index = indexes[0]
sources = {'photo': repo / 'assets/engineering-factory.png', 'video': repo / 'tools/fixtures/incident-test.mp4'}
report = {}
for entry in json.loads(index.read_text()):
    name = entry['name']
    assert pathlib.Path(name).name == name and name not in ('.', '..')
    key = entry['digest']
    assert len(key) == 64 and all(c in '0123456789abcdef' for c in key)
    file = index.parent / key / name
    assert file.resolve().is_relative_to(expected.resolve())
    assert file.stat().st_size == entry['size'] > 0 and digest(file.read_bytes()) == key
    kind = 'video' if file.suffix.lower() in ('.mov', '.mp4', '.m4v') else 'photo'
    assert kind not in report, 'duplicate asset kind'
    report[kind] = dict(size=entry['size'], sha256=key, matchesFixture=digest(sources[kind].read_bytes()) == key)
assert report.keys() == sources.keys()
receipt.write_text(json.dumps(report, indent=2))
print('PASS verified incident archive in simulator', json.dumps(report))
PY
    xcrun simctl shutdown "$device"
    continue
  fi
  xcodebuild -project "$ROOT/mobile/DeskBoxMobile/DeskBoxMobile.xcodeproj" -scheme DeskBoxMobile -configuration Debug \
    -destination "platform=iOS Simulator,id=$device" -derivedDataPath "$WORK/derived" \
    -parallel-testing-enabled NO -resultBundlePath "$OUT/$label-flows.xcresult" CODE_SIGNING_ALLOWED=NO test-without-building > "$OUT/$label-flows.log" 2>&1 || { tail -100 "$OUT/$label-flows.log"; exit 1; }
  container="$(xcrun simctl get_app_container "$device" com.deskbox.mobile data)"
  for route in home tasks task-editor projects incidents incident-editor ai ai-keyboard ai-large connection briefing conflicts hologram history settings settings-large home-large tasks-large projects-large incidents-large project-detail diagnostics ai-empty tool-history tool-history-large ai-attachment ai-attachment-large ai-settings ai-settings-large ai-local-settings ai-local-settings-large; do
    marker="$container/Documents/hologram-qa-$route.json"
    rm -f "$marker"
    if [[ "$route" == *-keyboard ]]; then
      xcrun simctl launch --terminate-running-process "$device" com.deskbox.mobile --hologram-preview "$route" --qa-keyboard
    else
      xcrun simctl launch --terminate-running-process "$device" com.deskbox.mobile --hologram-preview "$route"
    fi
    for attempt in {1..40}; do if [ -f "$marker" ]; then break; fi; sleep 0.5; done
    if [ ! -f "$marker" ]; then
      xcrun simctl io "$device" screenshot "$OUT/$label-$route-failed.png" || true
      xcrun simctl spawn "$device" log show --last 2m --style compact --predicate 'process == "DeskBoxMobile"' > "$OUT/$label-$route-process.log" 2>&1 || true
      echo "Native route did not confirm readiness: $label / $route" >&2
      exit 1
    fi
    cp "$marker" "$OUT/$label-$route.json"
    xcrun simctl io "$device" screenshot "$OUT/$label-$route.png"
    python3 - "$OUT/$label-$route.json" "$OUT/$label-$route.png" "$route" <<'PY'
import sys,json,struct
m=json.load(open(sys.argv[1]));assert m['route']==sys.argv[3] and m['active'] and m['simulatedVoice']
if m['route']=='hologram':assert m['idleTimerDisabled'],'Active hologram must disable automatic screen locking'
with open(sys.argv[2],'rb') as f:b=f.read(24)
assert b[:8]==b'\x89PNG\r\n\x1a\n';w,h=struct.unpack('>II',b[16:24])
assert abs(w-m['width']*m['scale'])<2 and abs(h-m['height']*m['scale'])<2,(w,h,m)
print('PASS native simulator route',m['route'],w,h,'pixels; active window',m['width'],m['height'],'points')
PY
  done
  xcrun simctl shutdown "$device"
done
exit "$incident_status"
