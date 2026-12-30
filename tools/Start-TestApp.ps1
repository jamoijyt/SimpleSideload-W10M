# Builds the app for this PC, registers it, and starts it with a folder standing in for the phone.
#   -Real     install for real through Windows instead of pretending
#   -Native   use the same .NET Native compiler as the phone (slower to build)
#   -NoBuild  use the last build
param([switch]$Real, [switch]$Native, [switch]$NoBuild, [switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
Get-Process SimpleSideload -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$root*" } | Stop-Process -Force
if (!$NoBuild) {
    $log = "$root\build\test.log"
    $config = if ($Native) { 'Release' } else { 'Debug' }
    $extra = if ($Native) { '/p:GenerateAppxPackageOnBuild=true', '/p:UapAppxPackageBuildMode=SideloadOnly', "/p:AppxPackageDir=$root\build\test-package/" } else { @() }
    & "$vs\MSBuild\Current\Bin\MSBuild.exe" "$root\app\SimpleSideload.csproj" /restore /m "/p:Configuration=$config" /p:Platform=x64 /p:WithMock=true @extra /v:minimal /nologo "/flp:logfile=$log;verbosity=minimal" | Out-Null
    $code = $LASTEXITCODE
    Select-String -Path $log -Pattern 'error|warning CS' | ForEach-Object { $_.Line.Replace($root, '') } | Sort-Object -Unique
    if ($code) { throw 'Build failed' }
}
if ($BuildOnly) { 'built'; exit 0 }
if ($Native) {
    # The compiled app only exists inside the package, so unpack it and register that.
    $package = Get-ChildItem "$root\build\test-package" -Recurse -Include *.appx, *.msix | Where-Object { $_.FullName -notmatch '\\Dependencies\\' } | Sort-Object LastWriteTime | Select-Object -Last 1
    $out = "$root\build\test-unpacked"
    Get-AppxPackage SimpleSideload | Where-Object { $_.InstallLocation -like "$root*" } | Remove-AppxPackage
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package.FullName, $out)
}
else {
    $out = "$root\build\app\x64\Debug"
    New-Item -ItemType Directory -Force "$out\Assets" | Out-Null
    Copy-Item "$root\app\Assets\*" "$out\Assets" -Force
}
Add-AppxPackage -Register "$out\AppxManifest.xml"
$family = (Get-AppxPackage SimpleSideload).PackageFamilyName
$state = "$env:LOCALAPPDATA\Packages\$family\LocalState"
New-Item -ItemType Directory -Force $state | Out-Null
Remove-Item "$state\crash.log", "$state\pretend" -ErrorAction SilentlyContinue
if (!$Real) { New-Item -ItemType File "$state\pretend" | Out-Null }
if (Test-Path "$root\build\testphone") { foreach ($place in 'phone', 'card') { robocopy "$root\build\testphone\$place" "$state\$place" /MIR /NJH /NJS /NP /NFL /NDL | Out-Null } }
Start-Process "shell:AppsFolder\$family!App"
"started $family"
exit 0
