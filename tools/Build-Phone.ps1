# Makes the package for the phone: build\phone\SimpleSideload.appx, signed, with the runtime packages it needs.
param([string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
$out = "$root\build\phone"; $signing = "$root\build\signing"; $work = "$root\build\phone-package"

if ($Version) {
    $manifest = "$root\app\Package.appxmanifest"
    $text = [IO.File]::ReadAllText($manifest) -replace '(<Identity [^>]*Version=")[^"]*', "`${1}$Version"
    [IO.File]::WriteAllText($manifest, $text)
}

# Windows only installs signed packages. This key is made here, stays in build\signing, and must never be published.
if (!(Test-Path "$signing\SimpleSideload.pfx")) {
    New-Item -ItemType Directory -Force $signing | Out-Null
    $cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=SimpleSideload' -FriendlyName 'Simple Sideload (made by Build-Phone.ps1)' -KeyUsage DigitalSignature -KeyExportPolicy Exportable `
        -CertStoreLocation 'Cert:\CurrentUser\My' -NotAfter (Get-Date).AddYears(10) -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    Export-PfxCertificate -Cert $cert -FilePath "$signing\SimpleSideload.pfx" -Password (New-Object Security.SecureString) | Out-Null
    Export-Certificate -Cert $cert -FilePath "$signing\SimpleSideload.cer" | Out-Null
    Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)"      # the file is enough
}

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
$log = "$root\build\phone.log"
& "$vs\MSBuild\Current\Bin\MSBuild.exe" "$root\app\SimpleSideload.csproj" /restore /m /p:Configuration=Release /p:Platform=ARM /p:WithMock=false /p:GenerateAppxPackageOnBuild=true `
    /p:UapAppxPackageBuildMode=SideloadOnly "/p:AppxPackageDir=$work/" /v:minimal /nologo "/flp:logfile=$log;verbosity=minimal" | Out-Null
$code = $LASTEXITCODE
Select-String -Path $log -Pattern 'error [A-Z]|warning [A-Z]' | ForEach-Object { $_.Line.Replace($root, '') } | Sort-Object -Unique
if ($code) { throw 'Build failed' }

$package = Get-ChildItem $work -Recurse -Include *.appx, *.msix | Where-Object { $_.FullName -notmatch '\\Dependencies\\' } | Select-Object -First 1
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item $package.FullName "$out\SimpleSideload.appx"
Copy-Item (Join-Path $package.DirectoryName 'Dependencies\ARM\*') $out
Copy-Item "$signing\SimpleSideload.cer" $out
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
& $signtool sign /fd SHA256 /f "$signing\SimpleSideload.pfx" "$out\SimpleSideload.appx" | Out-Null
if ($LASTEXITCODE) { throw 'Signing failed' }
Get-ChildItem $out | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 2) } } | Format-Table -AutoSize
