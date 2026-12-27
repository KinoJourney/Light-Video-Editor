# Check each archive independently of the packaging file list.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$pluginNames = @(
    'Plugins/SlowMotion.lve.dll', 'Plugins/FastMotion.lve.dll',
    'Plugins/Transitions.lve.dll', 'Plugins/TransitionPack.lve.dll', 'Plugins/Effects.lve.dll'
)
$names = @('LightVideoEditor.exe','Light.PluginApi.dll','ffmpeg.exe','ffprobe.exe','libmpv-2.dll','LICENSE','LGPL-2.1.txt','ThirdParty.txt') + $pluginNames
$hashes = @{}
foreach ($name in $names) { $hashes[$name] = (Get-FileHash -LiteralPath "artifacts/app/$name").Hash }

function Confirm-EditorArchive([string]$Path, [string[]]$Expected) {
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
    try {
        if ($zip.Entries.Count -ne $Expected.Count) { throw "Unexpected file count in $Path" }
        foreach ($name in $Expected) {
            $entry = $zip.GetEntry($name)
            if (!$entry) { throw "Missing $name in $Path" }
            $inputStream = $entry.Open()
            try {
                if ((Get-FileHash -InputStream $inputStream).Hash -ne $hashes[$name]) {
                    throw "Content mismatch for $name in $Path"
                }
            } finally { $inputStream.Dispose() }
        }
    } finally { $zip.Dispose() }
}
Confirm-EditorArchive 'artifacts/LightVideoEditor-Portable.zip' $names
Confirm-EditorArchive 'artifacts/LightVideoEditor-Plugins.zip' $pluginNames

# NSIS solid zlib stores size-prefixed payloads in a single raw DEFLATE stream.
$installer = [IO.File]::OpenRead((Resolve-Path 'artifacts/LightVideoEditor-Setup.exe').Path)
try {
    $stub = New-Object byte[] 1048576
    $read = $installer.Read($stub,0,$stub.Length)
    $offset = [Text.Encoding]::ASCII.GetString($stub,0,$read).IndexOf('NullsoftInst',[StringComparison]::Ordinal)
    if ($offset -lt 8) { throw 'NSIS signature missing' }
    $installer.Position = $offset + 20
    $stream = New-Object IO.Compression.DeflateStream($installer,[IO.Compression.CompressionMode]::Decompress)
    $reader = New-Object IO.BinaryReader($stream)
    $pending = @{}
    foreach ($name in $names) { $pending[$hashes[$name]] = $name }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $buffer = New-Object byte[] 65536
        while ($pending.Count -gt 0) {
            $remaining = $reader.ReadInt32()
            if ($remaining -lt 0 -or $remaining -gt 256MB) { throw 'Invalid NSIS block length' }
            $sha.Initialize()
            while ($remaining -gt 0) {
                $read = $reader.Read($buffer,0,[Math]::Min($remaining,$buffer.Length))
                if ($read -eq 0) { throw 'Truncated NSIS archive' }
                [void]$sha.TransformBlock($buffer,0,$read,$buffer,0)
                $remaining -= $read
            }
            [void]$sha.TransformFinalBlock($buffer,0,0)
            $pending.Remove([BitConverter]::ToString($sha.Hash).Replace('-',''))
        }
    } finally { $reader.Dispose(); $sha.Dispose() }
} finally { $installer.Dispose() }
Write-Output 'OK installer, portable and plugin binaries match'
