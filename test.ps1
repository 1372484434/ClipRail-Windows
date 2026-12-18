$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1" -Tests
& "$PSScriptRoot\build\PreviewTests.exe"
if ($LASTEXITCODE -ne 0) { throw "ClipRail tests failed (exit $LASTEXITCODE)" }
