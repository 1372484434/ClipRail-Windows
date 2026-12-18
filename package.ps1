$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1"
& "$PSScriptRoot\test.ps1"

Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$name = 'ClipRail-Windows-0.2.0.zip'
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

# Smoke-test the exact archived executable on the ephemeral hosted runner only.
if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
    $stage = Join-Path $env:RUNNER_TEMP ("ClipRail-" + [Guid]::NewGuid().ToString('N'))
    [IO.Compression.ZipFile]::ExtractToDirectory($target, $stage)
    $app = Start-Process -FilePath (Join-Path $stage 'ClipRail.exe') -PassThru
    try {
        if (!$app.WaitForInputIdle(12000)) { throw 'Packaged ClipRail did not start the UI loop.' }
        Start-Sleep -Seconds 3
        $settings = Join-Path $env:APPDATA 'ClipRail\settings.ini'
        if ($app.HasExited -or !(Test-Path $settings) -or
            !(Select-String -LiteralPath $settings -SimpleMatch 'welcomed=1' -Quiet) -or
            (Test-Path (Join-Path $env:APPDATA 'ClipRail\error.log'))) {
            throw 'Packaged ClipRail failed its first-run check.'
        }
        Write-Host 'PASS: packaged ClipRail.exe started with a responsive UI and first-run settings.'
    } finally {
        if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
        $app.Dispose()
    }
}

$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $target).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$dist\SHA256SUMS.txt", "$hash  $name`n", [Text.Encoding]::ASCII)
Write-Host "Packaged $target"
