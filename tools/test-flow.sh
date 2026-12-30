#!/bin/bash
# Goes through the app on this PC with the pretend phone, taking pictures on the way. Usage: tools/test-flow.sh [folder for pictures]
cd "$(dirname "$0")/.."; S="${1:-build/shots}"; mkdir -p "$S"; S="$(cygpath -m "$(realpath "$S")")"
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Start-TestApp.ps1 $START || exit 1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test-Ui.ps1 run "size 376 700|press phone|pause 300|press phone|press Downloads|wait Lantern|pause 700|shot $S/files.png|press select all|pause 500|shot $S/chosen.png|press *install |pause 1500|shot $S/installing.png|press add more|pause 500|shot $S/strip.png|press show installing|pause 4500|wait try again|pause 300|shot $S/finished.png|press done|press sd card|wait Games|press Games|wait *Game number|pause 600|shot $S/card.png|press settings|pause 900|shot $S/settings.png"
cat "$LOCALAPPDATA"/Packages/SimpleSideload_*/LocalState/crash.log 2>/dev/null && exit 1; true
