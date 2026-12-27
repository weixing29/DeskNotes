param(
    [string]$OutputName = "DeskNotes.exe", [switch]$Headless
)

$ErrorActionPreference = "Stop"
$OutputName = [System.IO.Path]::GetFileName($OutputName)

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Join-Path $root "src\DeskNotes"
$distDir = Join-Path $root "dist"
$assetsDir = Join-Path $root "assets"
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

$frameworkCsc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $frameworkCsc)) {
    $frameworkCsc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $frameworkCsc)) {
    throw "C# compiler not found. .NET Framework 4.x is required."
}

Add-Type -AssemblyName System.Drawing
$bitmap = New-Object System.Drawing.Bitmap 64, 64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

    $yellow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(250, 205, 65))
    $orange = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(226, 164, 38))
    $linePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(105, 80, 24)), 4
    $points = [System.Drawing.Point[]]@(
        [System.Drawing.Point]::new(9, 5),
        [System.Drawing.Point]::new(45, 5),
        [System.Drawing.Point]::new(56, 16),
        [System.Drawing.Point]::new(56, 59),
        [System.Drawing.Point]::new(9, 59)
    )
    $graphics.FillPolygon($yellow, $points)
    $fold = [System.Drawing.Point[]]@(
        [System.Drawing.Point]::new(45, 5),
        [System.Drawing.Point]::new(45, 16),
        [System.Drawing.Point]::new(56, 16)
    )
    $graphics.FillPolygon($orange, $fold)
    $graphics.DrawLine($linePen, 18, 27, 46, 27)
    $graphics.DrawLine($linePen, 18, 38, 46, 38)
    $graphics.DrawLine($linePen, 18, 49, 36, 49)
    $linePen.Dispose()
    $yellow.Dispose()
    $orange.Dispose()
}
finally {
    $graphics.Dispose()
}

$pngStream = New-Object System.IO.MemoryStream
try {
    $bitmap.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $pngStream.ToArray()
}
finally {
    $pngStream.Dispose()
    $bitmap.Dispose()
}

$iconPath = Join-Path $assetsDir "DeskNotes.ico"
$iconStream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($iconStream)
try {
    $writer.Write([Int16]0)
    $writer.Write([Int16]1)
    $writer.Write([Int16]1)
    $writer.Write([byte]64)
    $writer.Write([byte]64)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([Int16]1)
    $writer.Write([Int16]32)
    $writer.Write([Int32]$pngBytes.Length)
    $writer.Write([Int32]22)
    $writer.Write($pngBytes)
    $writer.Flush()
    [System.IO.File]::WriteAllBytes($iconPath, $iconStream.ToArray())
}
finally {
    $writer.Dispose()
    $iconStream.Dispose()
}

$sources = Get-ChildItem -Path $sourceDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
$references = @(
    "System.dll",
    "System.Core.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Runtime.Serialization.dll",
    "System.Security.dll",
    "System.Net.Http.dll",
    "System.IO.Compression.dll",
    "System.IO.Compression.FileSystem.dll"
)
$referenceArgs = $references | ForEach-Object { "/r:" + $_ }
$licensePath = Join-Path (Split-Path -Parent $root) "LICENSE"
if (Test-Path -LiteralPath $licensePath) { $referenceArgs += ("/resource:" + $licensePath + ",DeskNotes.MIT.txt") }
$manifest = Join-Path $sourceDir "app.manifest"
$exePath = Join-Path $distDir $OutputName
$testPath = Join-Path $distDir "DeskNotes.SelfTest.exe"

& $frameworkCsc /nologo /target:winexe /platform:anycpu /optimize+ `
    /main:DeskNotes.Program /win32icon:"$iconPath" /win32manifest:"$manifest" `
    ("/out:" + $exePath) $referenceArgs $sources
if ($LASTEXITCODE -ne 0) { throw "Application build failed." }

& $frameworkCsc /nologo /target:exe /platform:anycpu /optimize+ `
    /main:DeskNotes.SelfTest ("/out:" + $testPath) $referenceArgs $sources
if ($LASTEXITCODE -ne 0) { throw "Self-test build failed." }

Write-Output "Running storage and backup self-test..."
if ($Headless) { & $testPath --headless } else { & $testPath }
if ($LASTEXITCODE -ne 0) { throw "Self-test failed." }

Write-Output "Build complete:"
Write-Output ("  " + $exePath)
Write-Output ("  " + $testPath)
