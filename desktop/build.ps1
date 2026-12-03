param(
    [string]$VerifyDir = ""
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectRoot = Split-Path -Parent $Root
$SrcDir = Join-Path $Root "src"
$BuildDir = Join-Path $Root "build"
$DistDir = Join-Path $ProjectRoot "dist"
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $Csc)) {
    throw "C# compiler not found at $Csc"
}

New-Item -ItemType Directory -Force -Path $BuildDir | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "[1/5] Generating custom application icon (app.ico)..."
Add-Type -AssemblyName System.Drawing
$iconPath = Join-Path $BuildDir "app.ico"

function New-AppIconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [int]([Math]::Max(2, $size * 0.06))
    $rect = New-Object System.Drawing.Rectangle($pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad))
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(26, 32, 44))
    $accentBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(245, 166, 35))
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(245, 166, 35), [float]([Math]::Max(2, $size * 0.06)))

    $g.FillRectangle($bgBrush, $rect)
    $g.DrawRectangle($pen, $rect)

    # Top amber accent bar
    $barH = [int]([Math]::Max(3, $size * 0.14))
    $g.FillRectangle($accentBrush, $pad, $pad, ($size - 2 * $pad), $barH)

    # Text "TP" and "LS"
    $f1 = New-Object System.Drawing.Font("Segoe UI", [float]($size * 0.27), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $f2 = New-Object System.Drawing.Font("Segoe UI", [float]($size * 0.24), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center

    $rTop = New-Object System.Drawing.RectangleF($pad, ($pad + $barH), ($size - 2 * $pad), (($size - 2 * $pad - $barH) * 0.52))
    $rBot = New-Object System.Drawing.RectangleF($pad, ($pad + $barH + ($size - 2 * $pad - $barH) * 0.45), ($size - 2 * $pad), (($size - 2 * $pad - $barH) * 0.52))
    $g.DrawString("TP", $f1, $accentBrush, $rTop, $sf)
    $g.DrawString("LS", $f2, $whiteBrush, $rBot, $sf)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()

    $ms.Dispose(); $sf.Dispose(); $f1.Dispose(); $f2.Dispose()
    $pen.Dispose(); $whiteBrush.Dispose(); $accentBrush.Dispose(); $bgBrush.Dispose()
    $g.Dispose(); $bmp.Dispose()
    return ,$bytes
}

$sizes = @(16, 32, 48, 64, 128, 256)
$pngs = @()
foreach ($sz in $sizes) { $pngs += ,(New-AppIconPng $sz) }

$icoStream = New-Object System.IO.FileStream($iconPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($icoStream)
$bw.Write([UInt16]0)             # reserved
$bw.Write([UInt16]1)             # type = ICO
$bw.Write([UInt16]$sizes.Count)  # count
$offset = 6 + 16 * $sizes.Count
for ($idx = 0; $idx -lt $sizes.Count; $idx++) {
    $sz = $sizes[$idx]
    $data = $pngs[$idx]
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $pngs) { $bw.Write($data) }
$bw.Close()
$icoStream.Close()

Write-Host "[2/5] Compiling FanucTpLsConverter.exe..."
$appExe = Join-Path $DistDir "FanucTpLsConverter.exe"
$appSources = @(
    (Join-Path $SrcDir "Core\Lzss.cs"),
    (Join-Path $SrcDir "Core\Constants.cs"),
    (Join-Path $SrcDir "Core\Comments.cs"),
    (Join-Path $SrcDir "Core\TpToLs.cs"),
    (Join-Path $SrcDir "Core\LsToTp.cs"),
    (Join-Path $SrcDir "Core\TpCompatEngine.cs"),
    (Join-Path $SrcDir "App\UiTheme.cs"),
    (Join-Path $SrcDir "App\MainForm.cs"),
    (Join-Path $SrcDir "App\Program.cs")
)
& $Csc /nologo /optimize+ /target:winexe /platform:anycpu /utf8output `
    "/win32icon:$iconPath" `
    "/out:$appExe" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    $appSources
if ($LASTEXITCODE -ne 0) { throw "Failed to compile FanucTpLsConverter.exe" }
Write-Host "  -> Built $appExe ($((Get-Item $appExe).Length) bytes)"

if ($VerifyDir -ne "" -and (Test-Path $VerifyDir)) {
    Write-Host "[3/5] Running C# engine verification against $VerifyDir..."
    $proc = Start-Process -FilePath $appExe -ArgumentList "--verify", "`"$VerifyDir`"" -Wait -PassThru -NoNewWindow
    $resFile = Join-Path $DistDir "verify_result.txt"
    if (Test-Path $resFile) {
        Get-Content $resFile -Encoding UTF8 | Write-Host
        Remove-Item $resFile -Force
    }
    if ($proc.ExitCode -ne 0) { throw "C# engine verification failed (exit code $($proc.ExitCode))" }
} else {
    Write-Host "[3/5] Skipping verification (no -VerifyDir specified)."
}

Write-Host "[4/5] Compiling Uninstall.exe..."
$uninstExe = Join-Path $BuildDir "Uninstall.exe"
& $Csc /nologo /optimize+ /target:winexe /platform:anycpu /utf8output `
    "/win32icon:$iconPath" `
    "/out:$uninstExe" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    (Join-Path $SrcDir "Uninstaller\UninstallForm.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile Uninstall.exe" }
Write-Host "  -> Built $uninstExe ($((Get-Item $uninstExe).Length) bytes)"

Write-Host "[5/5] Packaging Setup Wizard EXE (FanucTpLsConverter_Setup.exe)..."
$readmeSrc = Join-Path $ProjectRoot "README.md"
$readmeTxt = Join-Path $BuildDir "README.txt"
Copy-Item $readmeSrc $readmeTxt -Force

$setupExe = Join-Path $DistDir "FanucTpLsConverter_Setup.exe"
& $Csc /nologo /optimize+ /target:winexe /platform:anycpu /utf8output `
    "/win32icon:$iconPath" `
    "/out:$setupExe" `
    "/resource:$appExe,FanucTpLsConverter.exe" `
    "/resource:$uninstExe,Uninstall.exe" `
    "/resource:$readmeTxt,README.txt" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    (Join-Path $SrcDir "Installer\WizardForm.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile FanucTpLsConverter_Setup.exe" }

Write-Host ""
Write-Host "=========================================="
Write-Host "BUILD SUCCESS!"
Write-Host "  Standalone App : $appExe ($((Get-Item $appExe).Length) bytes)"
Write-Host "  Setup Wizard   : $setupExe ($((Get-Item $setupExe).Length) bytes)"
Write-Host "=========================================="
