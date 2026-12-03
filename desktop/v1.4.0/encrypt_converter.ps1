param(
    [string]$Pin = "",
    [int]$Days = 14,
    [int]$MaxDays = 30,
    [int]$Iterations = 50000,
    [switch]$Install
)

$ErrorActionPreference = "Stop"
$dir  = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $dir "dist"
$csc  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$core = Join-Path $dir "FanucTpLsConverter_v12_core.exe"

Write-Host ""
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  FANUC TP <-> LS 변환기 v1.4.0 AES-256 암호화 빌더" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Cyan

$interactive = [string]::IsNullOrWhiteSpace($Pin)
if ($interactive) {
    $Pin = Read-Host "  6자리 실행 비밀번호 입력 (필수)"
    if ([string]::IsNullOrWhiteSpace($Pin)) { throw "비밀번호(-Pin)를 입력해야 합니다." }
    $dIn = Read-Host "  첫 실행 후 사용 기간(일) 입력 (Enter = 14일, 0 = 무제한)"
    if (-not [string]::IsNullOrWhiteSpace($dIn)) { $Days = [int]$dIn }
    if ($Days -gt 0) {
        $mIn = Read-Host "  최대 만료 기간(오늘부터 일수, Enter = 30일, 0 = 없음)"
        if (-not [string]::IsNullOrWhiteSpace($mIn)) { $MaxDays = [int]$mIn }
    } else {
        $MaxDays = 0
    }
}

if ($Pin.Length -lt 4) { throw "비밀번호는 최소 4자리 이상이어야 합니다." }

New-Item -ItemType Directory -Force -Path $dist | Out-Null
Get-Process -Name "FanucTpLsConverter" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# 1. Compile inner v1.4.0 App (no embedded core, will be bundled inside AES-256 payload)
$innerExe = Join-Path $env:TEMP ("ftlc_inner_" + [guid]::NewGuid().ToString("N") + ".exe")
$encDat   = Join-Path $env:TEMP ("ftlc_pay_" + [guid]::NewGuid().ToString("N") + ".dat")
try {
    & $csc /nologo /target:library /optimize+ "/out:$innerExe" `
        "/reference:$core" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
        "$dir\ConverterApp.cs"
    if ($LASTEXITCODE -ne 0) { throw "ConverterApp 컴파일 실패!" }

    # 2. Pack [appLen(4 BE)][appBytes][coreLen(4 BE)][coreBytes] -> GZip
    $appBytes  = [System.IO.File]::ReadAllBytes($innerExe)
    $coreBytes = [System.IO.File]::ReadAllBytes($core)

    $msPlain = New-Object System.IO.MemoryStream
    $bw = {
        param([System.IO.MemoryStream]$ms, [uint32]$v)
        $ms.WriteByte([byte](($v -shr 24) -band 0xFF))
        $ms.WriteByte([byte](($v -shr 16) -band 0xFF))
        $ms.WriteByte([byte](($v -shr 8) -band 0xFF))
        $ms.WriteByte([byte]($v -band 0xFF))
    }
    & $bw $msPlain ([uint32]$appBytes.Length)
    $msPlain.Write($appBytes, 0, $appBytes.Length)
    & $bw $msPlain ([uint32]$coreBytes.Length)
    $msPlain.Write($coreBytes, 0, $coreBytes.Length)
    $plainBundle = $msPlain.ToArray()

    $msGz = New-Object System.IO.MemoryStream
    $gz = New-Object System.IO.Compression.GZipStream($msGz, [System.IO.Compression.CompressionMode]::Compress, $true)
    $gz.Write($plainBundle, 0, $plainBundle.Length)
    $gz.Close()
    $gzBytes = $msGz.ToArray()

    # 3. Derive EncKey(32) + MacKey(32) via PBKDF2-HMAC-SHA256
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $buildIdBytes = New-Object byte[] 8;  $rng.GetBytes($buildIdBytes)
    $salt         = New-Object byte[] 16; $rng.GetBytes($salt)
    $iv           = New-Object byte[] 16; $rng.GetBytes($iv)
    $buildIdHex   = ([BitConverter]::ToString($buildIdBytes) -replace "-", "").ToLowerInvariant()

    # Pure PowerShell/.NET PBKDF2-HMAC-SHA256 (matching EncryptedLoader._C._K)
    $pwdBytes = [System.Text.Encoding]::UTF8.GetBytes($Pin)
    $dk = New-Object byte[] 64
    $hmac = New-Object System.Security.Cryptography.HMACSHA256 (,$pwdBytes)
    for ($blk = 1; $blk -le 2; $blk++) {
        $sb = New-Object byte[] ($salt.Length + 4)
        [Array]::Copy($salt, 0, $sb, 0, $salt.Length)
        $sb[$salt.Length]     = [byte](($blk -shr 24) -band 0xFF)
        $sb[$salt.Length + 1] = [byte](($blk -shr 16) -band 0xFF)
        $sb[$salt.Length + 2] = [byte](($blk -shr 8) -band 0xFF)
        $sb[$salt.Length + 3] = [byte]($blk -band 0xFF)
        $u = $hmac.ComputeHash($sb)
        $t = [byte[]]$u.Clone()
        for ($i = 1; $i -lt $Iterations; $i++) {
            $u = $hmac.ComputeHash($u)
            for ($j = 0; $j -lt 32; $j++) { $t[$j] = $t[$j] -bxor $u[$j] }
        }
        [Array]::Copy($t, 0, $dk, ($blk - 1) * 32, 32)
    }
    $hmac.Dispose()

    $encKey = New-Object byte[] 32; [Array]::Copy($dk, 0, $encKey, 0, 32)
    $macKey = New-Object byte[] 32; [Array]::Copy($dk, 32, $macKey, 0, 32)

    # 4. AES-256-CBC Encrypt
    $aes = [System.Security.Cryptography.Aes]::Create()
    $aes.KeySize = 256
    $aes.Mode = [System.Security.Cryptography.CipherMode]::CBC
    $aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7
    $aes.Key = $encKey
    $aes.IV = $iv
    $msEnc = New-Object System.IO.MemoryStream
    $cs = New-Object System.Security.Cryptography.CryptoStream($msEnc, $aes.CreateEncryptor(), [System.Security.Cryptography.CryptoStreamMode]::Write)
    $cs.Write($gzBytes, 0, $gzBytes.Length)
    $cs.FlushFinalBlock()
    $cipherBytes = $msEnc.ToArray()
    $aes.Dispose()

    # 5. Build authenticated package:
    # [0..3] Magic "FTL4" | [4..11] BuildId | [12..15] Days | [16..23] MaxExpiryUnix | [24..27] Iters | [28..43] Salt | [44..59] IV | [60..] Cipher | [last 32] HMAC-SHA256
    [int64]$maxExpUnix = 0
    $maxExpStr = "무제한"
    if ($MaxDays -gt 0) {
        $expUtc = [DateTime]::UtcNow.Date.AddDays($MaxDays).AddSeconds(86399)
        $maxExpUnix = [int64]($expUtc - (New-Object DateTime(1970,1,1,0,0,0,[DateTimeKind]::Utc))).TotalSeconds
        $maxExpStr = $expUtc.ToLocalTime().ToString("yyyy-MM-dd")
    }

    $msPkg = New-Object System.IO.MemoryStream
    $msPkg.Write([System.Text.Encoding]::ASCII.GetBytes("FTL4"), 0, 4)
    $msPkg.Write($buildIdBytes, 0, 8)
    & $bw $msPkg ([uint32]$Days)
    # 64-bit big endian MaxExpiryUnix
    for ($s = 56; $s -ge 0; $s -= 8) { $msPkg.WriteByte([byte](($maxExpUnix -shr $s) -band 0xFF)) }
    & $bw $msPkg ([uint32]$Iterations)
    $msPkg.Write($salt, 0, 16)
    $msPkg.Write($iv, 0, 16)
    $msPkg.Write($cipherBytes, 0, $cipherBytes.Length)

    $authPart = $msPkg.ToArray()
    $hmacMac = New-Object System.Security.Cryptography.HMACSHA256 (,$macKey)
    $mac = $hmacMac.ComputeHash($authPart)
    $hmacMac.Dispose()
    $msPkg.Write($mac, 0, 32)
    [System.IO.File]::WriteAllBytes($encDat, $msPkg.ToArray())

    # 6. Compile outer AES-256 Encrypted Loader EXE (compile with distinct assembly name to avoid CLR collision with embedded core)
    $loaderTmp = Join-Path $dist "FanucTpLsConverterLoader.exe"
    $appOut = Join-Path $dist "FanucTpLsConverter.exe"
    & $csc /nologo /target:winexe /optimize+ "/out:$loaderTmp" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
        "/resource:$encDat,_P.dat" `
        "$dir\EncryptedLoader.cs"
    if ($LASTEXITCODE -ne 0) { throw "EncryptedLoader 컴파일 실패!" }
    Copy-Item -Force $loaderTmp $appOut
    Remove-Item -Force $loaderTmp

    # 7. Compile SetupWizard packaging the encrypted EXE
    $setupOut = Join-Path $dist "FanucTpLsConverter_Setup.exe"
    & $csc /nologo /target:winexe /optimize+ "/out:$setupOut" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
        "/resource:$appOut,FanucTpLsConverter.exe" `
        "/resource:$dir\Uninstall.exe,Uninstall.exe" `
        "/resource:$dir\README.txt,README.txt" `
        "$dir\SetupWizard.cs"
    if ($LASTEXITCODE -ne 0) { throw "SetupWizard 컴파일 실패!" }

    # Copy installer to Downloads for easy sharing
    $dlSetup = "$(Join-Path $env:USERPROFILE "Downloads\FanucTpLsConverter_Setup.exe")"
    Copy-Item -Force $setupOut $dlSetup

    if ($Install) {
        Start-Process -FilePath $setupOut -ArgumentList "/S" -Wait -NoNewWindow
    }

    $exeKB = [Math]::Round((Get-Item $appOut).Length / 1024, 1)
    $setKB = [Math]::Round((Get-Item $setupOut).Length / 1024, 1)
    $daysStr = if ($Days -gt 0) { "첫 실행 후 ${Days}일" } else { "무제한" }

    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "  ✔ 변환기 v1.4.0 AES-256 암호화 빌드 완료!" -ForegroundColor Green
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "  단독 실행 파일 : $appOut ($exeKB KB)"
    Write-Host "  배포 설치 파일 : $setupOut ($setKB KB)"
    Write-Host "  다운로드 복사  : $dlSetup"
    Write-Host "  비밀번호       : $Pin"
    Write-Host "  사용 기간      : $daysStr"
    Write-Host "  최대 만료일    : $maxExpStr"
    Write-Host "  빌드 ID        : $buildIdHex"
    if ($Install) { Write-Host "  로컬 설치      : 완료 (바탕화면 아이콘 최신화)" -ForegroundColor Cyan }
    Write-Host "==========================================================" -ForegroundColor Green
}
finally {
    Remove-Item -Force $innerExe, $encDat -ErrorAction SilentlyContinue
}
