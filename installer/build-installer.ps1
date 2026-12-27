# Builds installer\Output\DisplayTool-Setup-<version>.exe
#   1. publishes DisplayTool as one self-contained exe (the PC it's installed on needs no .NET)
#   2. draws the setup wizard pictures from logo.png
#   3. compiles installer\DisplayTool.iss with Inno Setup 6
# Usage (from anywhere):  powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1

$ErrorActionPreference = 'Stop'
$installerDir = $PSScriptRoot
$root = Split-Path $installerDir -Parent
$project = Join-Path $root 'src\DisplayTool\DisplayTool.csproj'
$publishDir = Join-Path $root 'publish\win-x64'

# ---- Version from the project file ----
[xml]$csproj = Get-Content $project
$version = ($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { $version = '0.1.0' }
Write-Host "DisplayTool $version"

# ---- Inno Setup compiler ----
$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw 'Inno Setup 6 was not found. Install it with:  winget install --id JRSoftware.InnoSetup -e --scope user'
}

# ---- Publish ----
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
& dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o $publishDir --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

# ---- Wizard pictures (BMP is what Inno Setup reads) ----
Add-Type -AssemblyName System.Drawing
$logo = [System.Drawing.Image]::FromFile((Join-Path $root 'logo.png'))
function New-WizardImage([int]$width, [int]$height, [string]$file, [System.Drawing.Color]$background, [double]$logoFraction) {
    $bmp = New-Object System.Drawing.Bitmap $width, $height, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear($background)
    if ($height -gt $width * 1.5) {
        # Tall welcome-page image: soft vertical gradient with the logo in the upper part.
        $top = [System.Drawing.Color]::FromArgb(255, 0x26, 0x2B, 0x4D)
        $bottom = [System.Drawing.Color]::FromArgb(255, 0x0B, 0x0D, 0x18)
        $rect = New-Object System.Drawing.Rectangle 0, 0, $width, $height
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $top, $bottom, 90
        $g.FillRectangle($brush, $rect)
        $brush.Dispose()
        $size = [int]($width * $logoFraction)
        $g.DrawImage($logo, [int](($width - $size) / 2), [int]($height * 0.18), $size, $size)
    } else {
        $size = [int]($width * $logoFraction)
        $g.DrawImage($logo, [int](($width - $size) / 2), [int](($height - $size) / 2), $size, $size)
    }
    $g.Dispose()
    $bmp.Save((Join-Path $installerDir $file), [System.Drawing.Imaging.ImageFormat]::Bmp)
    $bmp.Dispose()
}
New-WizardImage 55 55 'wizard-small-55.bmp' ([System.Drawing.Color]::White) 0.92
New-WizardImage 110 110 'wizard-small-110.bmp' ([System.Drawing.Color]::White) 0.92
New-WizardImage 164 314 'wizard-large-164.bmp' ([System.Drawing.Color]::Black) 0.72
New-WizardImage 328 628 'wizard-large-328.bmp' ([System.Drawing.Color]::Black) 0.72
$logo.Dispose()

# ---- Compile ----
& $iscc "/DAppVersion=$version" "/DPublishDir=$publishDir" (Join-Path $installerDir 'DisplayTool.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }

$setup = Join-Path $installerDir "Output\DisplayTool-Setup-$version.exe"
Write-Host ""
Write-Host "Installer: $setup ($([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB)"
