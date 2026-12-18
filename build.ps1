param([switch]$Tests)

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    # Use the C# 5 compiler bundled with .NET Framework 4.8.
    $framework = if ([Environment]::Is64BitOperatingSystem) { 'Framework64' } else { 'Framework' }
    $fw = Join-Path $env:WINDIR "Microsoft.NET\$framework\v4.0.30319"
    $csc = Join-Path $fw 'csc.exe'
    if (!(Test-Path -LiteralPath $csc)) { throw "Missing .NET Framework compiler: $csc" }

    New-Item -ItemType Directory -Force -Path build | Out-Null
    $options = @(
        '/nologo', '/platform:anycpu', '/optimize+', '/codepage:65001',
        '/win32manifest:src\app.manifest', '/win32icon:assets\ClipRail.ico',
        '/resource:assets\ClipRail.ico,ClipRail.ico',
        "/r:$fw\WPF\PresentationCore.dll", "/r:$fw\WPF\PresentationFramework.dll",
        "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\System.Xaml.dll",
        '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
        '/r:Microsoft.VisualBasic.dll', '/r:System.Security.dll', '/r:System.Xml.dll', '/r:System.dll', '/r:System.Core.dll'
    )
    $sources = @(Get-ChildItem -File 'src\*.cs' | Sort-Object Name | ForEach-Object FullName)
    if ($Tests) {
        $output = 'build\PreviewTests.exe'
        $options += '/target:exe', '/main:ClipRail.PreviewTests'
        $sources += @(Get-ChildItem -File 'tests\*.cs' | Sort-Object Name | ForEach-Object FullName)
    } else {
        $output = 'build\ClipRail.exe'
        $options += '/target:winexe'
    }
    & $csc @options "/out:$output" @sources
    if ($LASTEXITCODE -ne 0) { throw "Failed to build $output (csc exit $LASTEXITCODE)" }
    Write-Host "Built $output"
} finally {
    Pop-Location
}
