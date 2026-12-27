param([switch]$Test, [switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$dest = 'artifacts/app'
New-Item -ItemType Directory -Force -Path $dest,'.tools' | Out-Null
function Get-Archive($Name, $Url, $Expected) {
    $path = ".tools/$Name.zip"
    if (!(Test-Path -LiteralPath $path)) {
        curl.exe -fsSL --retry 2 -o "$path.partial" $Url
        if ($LASTEXITCODE) {throw "Download failed: $Name"}
        Move-Item -LiteralPath "$path.partial" -Destination $path
    }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $Expected) {throw "Checksum mismatch: $Name"}
}
Get-Archive ffmpeg 'https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip' 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD'
Get-Archive mpv 'https://api.nuget.org/v3-flatcontainer/endpne.libmpv.windows/0.41.0/endpne.libmpv.windows.0.41.0.nupkg' '99811FA17D8D14C64C5F35A230D8F77FAAB63AAA85097F67D272F781E677C252'
if (!(Test-Path "$dest/ffmpeg.exe") -or !(Test-Path "$dest/ffprobe.exe")) {
    tar.exe -xf .tools/ffmpeg.zip -C $dest --strip-components 2 ffmpeg-9.1-essentials_build/bin/ffmpeg.exe ffmpeg-9.1-essentials_build/bin/ffprobe.exe
    if ($LASTEXITCODE) {throw 'FFmpeg extraction failed'}
}
if (!(Test-Path "$dest/libmpv-2.dll")) {
    tar.exe -xf .tools/mpv.zip -C $dest --strip-components 2 build/x64/libmpv-2.dll
    if ($LASTEXITCODE) {throw 'libmpv extraction failed'}
}
tar.exe -xf .tools/ffmpeg.zip -C $dest --strip-components 1 ffmpeg-9.1-essentials_build/LICENSE
if ($LASTEXITCODE) {throw 'Missing license'}
$refs = @('/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
foreach ($a in 'WindowsBase','PresentationCore','PresentationFramework') { $refs += "/r:$framework\WPF\$a.dll" }
$src = @(Get-ChildItem -LiteralPath src -Recurse -Filter *.cs | ForEach-Object {$_.FullName})
$res = @(Get-ChildItem -LiteralPath src -Recurse -Filter *.xaml | ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
$opts = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/utf8output')
$api = "$dest/Light.PluginApi.dll"
& $csc @opts /target:library "/out:$api" sdk\PluginApi.cs
if ($LASTEXITCODE) {throw 'Plugin API build failed'}
$refs += "/r:$api"
New-Item -ItemType Directory -Force -Path "$dest/Plugins" | Out-Null
if (Test-Path plugins) {
    foreach ($module in Get-ChildItem -LiteralPath plugins -Filter *.cs) {
        $library = "$dest/Plugins/$($module.BaseName).lve.dll"
        & $csc @opts /target:library "/r:$api" "/out:$library" $module.FullName
        if ($LASTEXITCODE) {throw "Module build failed: $module"}
    }
}
if (Test-Path 'src/Editor.cs') {
    & $csc @opts @refs @res /target:winexe "/out:$dest/LightVideoEditor.exe" /win32manifest:src/app.manifest /win32icon:src/editor.ico @src
    if ($LASTEXITCODE) {throw 'Build failed'}
}
if ($Test) {
    Copy-Item -LiteralPath $api -Destination artifacts
    $tests = @(Get-ChildItem -LiteralPath tests -Filter *.cs | ForEach-Object {$_.FullName})
    & $csc @opts @refs @res /main:Light.Tests /out:artifacts/Tests.exe @src @tests
    if ($LASTEXITCODE) {throw 'Test build failed'}
    $env:PATH = "$(Resolve-Path $dest);$env:PATH"
    & ./artifacts/Tests.exe
    if ($LASTEXITCODE) {throw 'Tests failed'}
}
if ($Package) { & ./packaging/package.ps1 }
