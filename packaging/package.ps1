$ErrorActionPreference='Stop'
Get-Archive nsis 'https://api.nuget.org/v3-flatcontainer/nsis-tool/3.13.0/nsis-tool.3.13.0.nupkg' '11B9880836E6D25389A63D2D3F547FD8638C094E5BED4B7AE436E252F8511E3C'
New-Item -ItemType Directory -Force -Path .tools/nsis | Out-Null
tar.exe -xf .tools/nsis.zip -C .tools/nsis
if ($LASTEXITCODE) {throw 'NSIS extraction failed'}
if (!(Test-Path .tools/lgpl.txt)) {
    curl.exe -fsSL --retry 2 -o .tools/lgpl.txt 'https://www.gnu.org/licenses/old-licenses/lgpl-2.1.txt'
    if ($LASTEXITCODE) {throw 'Download failed: LGPL'}
}
if ((Get-FileHash .tools/lgpl.txt).Hash -ne '20E50FE7AAE3E56378EBF0417D9DE904F55A0E61E4DF315333E632A4D3555D95') {throw 'Checksum mismatch: LGPL'}
Copy-Item -LiteralPath .tools/lgpl.txt -Destination artifacts/app/LGPL-2.1.txt
Copy-Item -LiteralPath packaging/ThirdParty.txt -Destination artifacts/app
$portable = 'artifacts/LightVideoEditor-Portable.zip'
$setup = 'artifacts/LightVideoEditor-Setup.exe'
$bundle = 'artifacts/LightVideoEditor-Plugins.zip'
$plugins = @(
    'Plugins/SlowMotion.lve.dll', 'Plugins/FastMotion.lve.dll',
    'Plugins/Transitions.lve.dll', 'Plugins/TransitionPack.lve.dll', 'Plugins/Effects.lve.dll'
)
$files = @('LightVideoEditor.exe','Light.PluginApi.dll','ffmpeg.exe','ffprobe.exe','libmpv-2.dll','LICENSE','LGPL-2.1.txt','ThirdParty.txt') + $plugins
tar.exe -acf $portable -C artifacts/app @files
if ($LASTEXITCODE) {throw 'Portable ZIP failed'}
tar.exe -acf $bundle -C artifacts/app @plugins
if ($LASTEXITCODE) {throw 'Plugins ZIP failed'}
& ./.tools/nsis/tools/makensis.exe /V2 packaging\installer.nsi
if ($LASTEXITCODE) {throw 'Installer failed'}
& ./packaging/verify.ps1
Get-FileHash $portable,$setup,$bundle | ForEach-Object {"$($_.Hash)  $(Split-Path -Leaf $_.Path)"} | Set-Content -Encoding Ascii artifacts/SHA256SUMS.txt
Get-Item $portable,$setup,$bundle | Select-Object Name,Length
