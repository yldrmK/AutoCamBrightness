param(
    [string]$IsccPath = (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csprojPath = Join-Path $scriptDir "AutoCamBrightness.csproj"
$publishDir = Join-Path $scriptDir "publish"
$issPath = Join-Path $scriptDir "installer\AutoCamBrightness.iss"
$distSetupDir = Join-Path $scriptDir "dist-setup"
$expectedSetupPath = Join-Path $distSetupDir "AutoCamBrightness-Setup-2.0.0.exe"

if (-not (Test-Path $IsccPath)) {
    $cmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($cmd) {
        $IsccPath = $cmd.Source
    } else {
        throw "ISCC.exe not found at: $IsccPath"
    }
}

if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}

Write-Host "Publishing self-contained single-file binary to $publishDir ..." -ForegroundColor Cyan
dotnet publish $csprojPath -p:PublishProfile=Setup-win-x64 -o $publishDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$publishedExe = Join-Path $publishDir "AutoCamBrightness.exe"
if (-not (Test-Path $publishedExe)) {
    throw "Published executable not found: $publishedExe"
}

Write-Host "Building Inno Setup installer with $IsccPath ..." -ForegroundColor Cyan
& $IsccPath $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE"
}

if (-not (Test-Path $expectedSetupPath)) {
    throw "Setup executable was not generated at: $expectedSetupPath"
}

$info = Get-Item $expectedSetupPath
$sizeMb = [Math]::Round($info.Length / 1MB, 2)
Write-Host "Setup built successfully: $($info.FullName) ($($info.Length) bytes / $sizeMb MB)" -ForegroundColor Green
