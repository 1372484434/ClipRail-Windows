$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1"
& "$PSScriptRoot\test.ps1"

Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$name = 'ClipRail-Windows-0.1.0.zip'
$target = Join-Path $dist $name
$temp = Join-Path $dist "$([Guid]::NewGuid()).zip"

# Select release files explicitly so local build products cannot enter the archive.
$files = [ordered]@{
    'ClipRail.exe' = 'build\ClipRail.exe'
    'LICENSE' = 'LICENSE'
    'README.md' = 'README.md'
}
Get-ChildItem -LiteralPath "$PSScriptRoot\docs" -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($PSScriptRoot.Length + 1).Replace('\', '/')
    if ($relative -notmatch '/\.' -and $_.Extension -in '.md', '.png', '.jpg', '.webp', '.svg', '.gif') {
        $files[$relative] = $relative
    }
}

try {
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($entry in $files.GetEnumerator()) {
            $source = Join-Path $PSScriptRoot $entry.Value
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $source, $entry.Key) | Out-Null
        }
    } finally {
        $zip.Dispose()
    }
    Move-Item -LiteralPath $temp -Destination $target -Force
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}

$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $target).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$dist\SHA256SUMS.txt" -Value "$hash  $name" -Encoding ascii
Write-Host "Packaged $target"
