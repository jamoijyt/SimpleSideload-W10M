#!/bin/bash
# Counts installs whose answer never arrives, on the real Windows engine. Installs Microsoft's MIDI sounds package and removes it again.
cd "$(dirname "$0")/.."; P="powershell -NoProfile -ExecutionPolicy Bypass -File"
[ -n "$1" ] || $P tools/Start-TestApp.ps1 -Native -BuildOnly || exit 1
$P tools/Start-TestApp.ps1 -Native -NoBuild -Real >/dev/null; sleep 1; powershell -NoProfile -Command "Get-Process SimpleSideload | Stop-Process"
L=$(ls -d "$LOCALAPPDATA"/Packages/SimpleSideload_*/LocalState)
cp "/c/Program Files (x86)/Microsoft SDKs/Windows Kits/10/ExtensionSDKs/Microsoft.Midi.GmDls/10.0.26100.0/Appx/Neutral/MidiVoices.appx" "$L/midi.appx"
rm -f "$L/lost.log"; cygpath -w "$L/midi.appx" > "$L/lost"
powershell -NoProfile -Command 'Start-Process "shell:AppsFolder\$((Get-AppxPackage SimpleSideload).PackageFamilyName)!App"'
for i in $(seq 45); do grep -q "^answered" "$L/lost.log" 2>/dev/null && break; sleep 1; done
echo "still running: $(tasklist | grep -c SimpleSideload)"
cat "$L/lost.log" "$L/crash.log" 2>/dev/null; echo
powershell -NoProfile -Command "Get-AppxPackage -PackageTypeFilter Framework Microsoft.Midi.GmDls | Remove-AppxPackage"
