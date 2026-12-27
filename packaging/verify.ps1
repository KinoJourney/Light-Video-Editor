# Compare the two distributions with the exact binaries from this build.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$names = @('LightVideoEditor.exe','ffmpeg.exe','ffprobe.exe','libmpv-2.dll','LICENSE','LGPL-2.1.txt','ThirdParty.txt')
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path 'artifacts/LightVideoEditor-Portable.zip').Path)
try {
    if ($zip.Entries.Count -ne $names.Count) { throw 'Unexpected portable file count' }
    foreach ($name in $names) {
        $entry = $zip.GetEntry($name)
        if (!$entry) { throw "Missing $name in portable archive" }
        $inputStream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $inputStream).Hash -ne (Get-FileHash "artifacts/app/$name").Hash) {
                throw "Portable content mismatch: $name"
            }
        } finally { $inputStream.Dispose() }
    }
} finally { $zip.Dispose() }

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
    foreach ($name in $names) { $pending[(Get-FileHash "artifacts/app/$name").Hash] = $name }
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
Write-Output 'OK installer and portable binaries match'
