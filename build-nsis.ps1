# Capture Drag NSIS Installer Build Script
# Usage: powershell -ExecutionPolicy Bypass -File build-nsis.ps1

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "🔨 Capture Drag NSIS Installer Build" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Step 1: Release Build
Write-Host "📦 Step 1: Starting Release build..." -ForegroundColor Yellow
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true

if ($LASTEXITCODE -ne 0) {
    Write-Host "❌ Build failed!" -ForegroundColor Red
    exit 1
}

Write-Host "✅ Build completed!" -ForegroundColor Green
Write-Host ""

# Step 2: Verify build files
$publishPath = "bin\Release\net8.0-windows\win-x64\publish\CaptureDrag.exe"
if (-not (Test-Path $publishPath)) {
    Write-Host "❌ Build file not found: $publishPath" -ForegroundColor Red
    exit 1
}

Write-Host "✅ Build file verified: $publishPath" -ForegroundColor Green
Write-Host ""

# Step 3: Find NSIS Compiler (makensis.exe)
Write-Host "🔍 Step 2: Finding NSIS compiler..." -ForegroundColor Yellow

$nsisPaths = @(
    "C:\Program Files (x86)\NSIS\makensis.exe",
    "C:\Program Files\NSIS\makensis.exe",
    "$env:ProgramFiles\NSIS\makensis.exe",
    "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
)

$nsisPath = $null
foreach ($path in $nsisPaths) {
    if (Test-Path $path) {
        $nsisPath = $path
        break
    }
}

# Recursive search (may be slow)
if (-not $nsisPath) {
    Write-Host "   Recursive search... (may take a while)" -ForegroundColor Gray
    $found = Get-ChildItem "C:\Program Files*" -Filter "makensis.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) {
        $nsisPath = $found.FullName
    }
}

if (-not $nsisPath) {
    Write-Host "❌ NSIS not found!" -ForegroundColor Red
    Write-Host ""
    Write-Host "📝 Manual installation:" -ForegroundColor Yellow
    Write-Host "   1. Download NSIS from https://nsis.sourceforge.io/Download" -ForegroundColor White
    Write-Host "   2. Install and run this script again" -ForegroundColor White
    Write-Host ""
    Write-Host "🔧 Or compile manually:" -ForegroundColor Yellow
    Write-Host "   1. Open NSIS compiler" -ForegroundColor White
    Write-Host "   2. Load installer.nsi file" -ForegroundColor White
    Write-Host "   3. Compile" -ForegroundColor White
    Write-Host ""
    exit 1
}

Write-Host "✅ NSIS found: $nsisPath" -ForegroundColor Green
Write-Host ""

# Step 4: Compile installer
Write-Host "📦 Step 3: Compiling installer..." -ForegroundColor Yellow

if (-not (Test-Path "installer.nsi")) {
    Write-Host "❌ installer.nsi file not found!" -ForegroundColor Red
    exit 1
}

# Create installer directory if not exists
if (-not (Test-Path "installer")) {
    New-Item -ItemType Directory -Path "installer" | Out-Null
}

& $nsisPath "installer.nsi"

if ($LASTEXITCODE -ne 0) {
    Write-Host "❌ Installer compilation failed!" -ForegroundColor Red
    exit 1
}

# Step 5: Verify result
$installerPath = "installer\CaptureDrag_beta_3.1_installer.exe"
if (Test-Path $installerPath) {
    $fileSize = (Get-Item $installerPath).Length / 1MB
    Write-Host ""
    Write-Host "========================================" -ForegroundColor Green
    Write-Host "✅ Build Complete!" -ForegroundColor Green
    Write-Host "========================================" -ForegroundColor Green
    Write-Host ""
    Write-Host "📁 Installer location: $installerPath" -ForegroundColor Cyan
    Write-Host "📊 File size: $([math]::Round($fileSize, 2)) MB" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "🚀 Next steps:" -ForegroundColor Yellow
    Write-Host "   1. Test installation" -ForegroundColor White
    Write-Host "   2. Verify desktop shortcut is created" -ForegroundColor White
    Write-Host "   3. Upload to GitHub Releases if successful" -ForegroundColor White
    Write-Host ""
} else {
    Write-Host "❌ Installer file not created!" -ForegroundColor Red
    Write-Host "Expected location: $installerPath" -ForegroundColor Yellow
    exit 1
}

