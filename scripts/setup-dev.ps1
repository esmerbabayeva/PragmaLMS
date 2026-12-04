# ==============================================================================
# Pragma LMS - Lokal Tərtibat Mühiti üçün Təhlükəsiz İlkin Quraşdırma Skripti
# Windows PowerShell 5.1 və daha yeni versiyalarla tam uyğundur.
# Bu skript şifrələri gizli (AsSecureString) daxil etdirir və dotnet user-secrets
# anbarına qeyd edir. Heç bir şifrə və ya açar mətn faylına və ya konsola yazılmır.
# ==============================================================================

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  Pragma LMS - Lokal Təhlükəsiz Quraşdırma (Dev Setup)    " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host ""

$apiProjectPath = Join-Path $PSScriptRoot "..\src\Pragma.API"
if (-not (Test-Path $apiProjectPath)) {
    Write-Error "Pragma.API layihə qovluğu tapılmadı: $apiProjectPath"
    exit 1
}

$apiCsproj = Join-Path $apiProjectPath "Pragma.API.csproj"
if (-not (Test-Path $apiCsproj)) {
    Write-Error "Pragma.API.csproj faylı tapılmadı: $apiCsproj"
    exit 1
}

# 1. UserSecretsId yoxlanışı və avtomatik inisializasiya
$csprojContent = Get-Content -Path $apiCsproj -Raw
if ($csprojContent -notmatch "<UserSecretsId>") {
    Write-Host "Pragma.API.csproj faylında UserSecretsId tapılmadı. Inisializasiya edilir..." -ForegroundColor Yellow
    dotnet user-secrets init --project $apiProjectPath
    if ($LASTEXITCODE -ne 0) {
        Write-Error "XƏTA: 'dotnet user-secrets init' uğursuz oldu! (ExitCode: $LASTEXITCODE)"
        exit 1
    }
    Write-Host "UserSecretsId uğurla əlavə edildi." -ForegroundColor Green
}

# 2. Jwt:SecretKey yoxlanışı (yoxdursa 48 simvolluq kriptoqrafik təsadüfi açar generasiya edilir)
Write-Host "`n1. JWT Açarının (Jwt:SecretKey) yoxlanılması..." -ForegroundColor Cyan
$existingSecrets = dotnet user-secrets list --project $apiProjectPath 2>&1
$jwtExists = $false
foreach ($line in $existingSecrets) {
    if ($line -match "^\s*Jwt:SecretKey\s*=") {
        $jwtExists = $true
        break
    }
}

if ($jwtExists) {
    Write-Host "  [OK] 'Jwt:SecretKey' artıq user-secrets anbarında mövcuddur (üzərinə yazılmadı)." -ForegroundColor Green
} else {
    Write-Host "  'Jwt:SecretKey' tapılmadı. 48 simvolluq təhlükəsiz təsadüfi açar generasiya edilir..." -ForegroundColor Yellow
    $chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $randomBytes = New-Object byte[] 48
    $rng.GetBytes($randomBytes)
    $keyChars = New-Object char[] 48
    for ($i = 0; $i -lt 48; $i++) {
        $keyChars[$i] = $chars[$randomBytes[$i] % $chars.Length]
    }
    $generatedJwtKey = -join $keyChars
    
    # User-secrets-ə yaz
    dotnet user-secrets set "Jwt:SecretKey" "$generatedJwtKey" --project $apiProjectPath | Out-Null
    $jwtSetExit = $LASTEXITCODE
    
    # Dərhal yaddaşdan təmizlə
    $generatedJwtKey = $null
    $randomBytes = $null
    $keyChars = $null
    [System.GC]::Collect()

    if ($jwtSetExit -ne 0) {
        Write-Error "XƏTA: 'Jwt:SecretKey' user-secrets anbarına yazıla bilmədi! (ExitCode: $jwtSetExit)"
        exit 1
    }
    Write-Host "  [OK] 'Jwt:SecretKey' uğurla generasiya edildi və anbara yazıldı." -ForegroundColor Green
}

# 3. Köməkçi: Şifrə mürəkkəbliyinin yoxlanışı və təhlükəsiz qəbulu
function Get-ValidatedPassword {
    param (
        [string]$PromptTitle,
        [string]$PromptLabel
    )

    while ($true) {
        Write-Host "`n$PromptTitle" -ForegroundColor Yellow
        $sec = Read-Host -Prompt "$PromptLabel" -AsSecureString
        if (-not $sec) {
            Write-Host "XƏTA: Şifrə boş ola bilməz!" -ForegroundColor Red
            continue
        }

        $plain = [System.Net.NetworkCredential]::new("", $sec).Password
        $issues = @()

        if ($plain.Length -lt 8) {
            $issues += "Minimum 8 simvol olmalıdır (hazırda: $($plain.Length))"
        }
        if ($plain -notmatch '[A-Z]') {
            $issues += "Ən azı 1 böyük hərf (A-Z) olmalıdır"
        }
        if ($plain -notmatch '[a-z]') {
            $issues += "Ən azı 1 kiçik hərf (a-z) olmalıdır"
        }
        if ($plain -notmatch '[0-9]') {
            $issues += "Ən azı 1 rəqəm (0-9) olmalıdır"
        }
        if ($plain -notmatch '[^a-zA-Z0-9]') {
            $issues += "Ən azı 1 xüsusi simvol (!@#$%^&*...) olmalıdır"
        }

        if ($issues.Count -gt 0) {
            Write-Host "XƏBƏRDARLIQ: Şifrə sistemin vahid PasswordPolicy təhlükəsizlik qaydalarına tam uyğun deyil:" -ForegroundColor Yellow
            foreach ($issue in $issues) {
                Write-Host "  - $issue" -ForegroundColor DarkYellow
            }
            $choice = Read-Host -Prompt "Yenə də bu şifrə ilə davam etmək istəyirsiniz? (b/x - bəli/xeyr, default: x)"
            if ($choice -ne "b" -and $choice -ne "B" -and $choice -ne "y" -and $choice -ne "Y") {
                continue
            }
        }

        return $plain
    }
}

# 4. SuperAdmin və Demo istifadəçi şifrələrinin alınması
$adminPlain = Get-ValidatedPassword -PromptTitle "2. Admin hesabı üçün şifrə (admin@pragma.edu.az):" -PromptLabel "Admin Şifrəsi"
$defaultPlain = Get-ValidatedPassword -PromptTitle "3. Digər demo istifadəçilər üçün standart şifrə (müəllim və tələbələr):" -PromptLabel "Demo İstifadəçi Şifrəsi"

# 5. User-secrets anbarına yazılması və çıxış kodunun yoxlanması
try {
    Write-Host "`nŞifrələr user-secrets anbarına yazılır..." -ForegroundColor Cyan

    dotnet user-secrets set "Seed:AdminPassword" "$adminPlain" --project $apiProjectPath | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Error "XƏTA: 'Seed:AdminPassword' user-secrets anbarına yazıla bilmədi! (ExitCode: $LASTEXITCODE)"
        exit 1
    }

    dotnet user-secrets set "Seed:DefaultPassword" "$defaultPlain" --project $apiProjectPath | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Error "XƏTA: 'Seed:DefaultPassword' user-secrets anbarına yazıla bilmədi! (ExitCode: $LASTEXITCODE)"
        exit 1
    }

    # 5b. Daily:ApiKey (Könüllü - Canlı dərslər üçün)
    Write-Host "`n4. Daily.co API açarı (Daily:ApiKey) - Könüllü:" -ForegroundColor Cyan
    Write-Host "   (Əgər Daily.co açarınız yoxdursa, Enter sıxaraq keçə bilərsiniz. Fallback rejimi aktiv olacaq)" -ForegroundColor Gray
    $dailyKeySec = Read-Host -Prompt "Daily.co API Key (boş buraxıla bilər)" -AsSecureString
    if ($dailyKeySec) {
        $dailyPlain = [System.Net.NetworkCredential]::new("", $dailyKeySec).Password
        if (-not [string]::IsNullOrWhiteSpace($dailyPlain)) {
            dotnet user-secrets set "Daily:ApiKey" "$dailyPlain" --project $apiProjectPath | Out-Null
            if ($LASTEXITCODE -eq 0) {
                Write-Host "  [OK] Daily:ApiKey user-secrets anbarına yazıldı." -ForegroundColor Green
            }
        }
        $dailyPlain = $null
        $dailyKeySec = $null
        [System.GC]::Collect()
    }
}
finally {
    $adminPlain = $null
    $defaultPlain = $null
    [System.GC]::Collect()
}

# 6. Sonda yalnız açar adlarının göstərilməsi (dəyərlər gizli saxlanılır)
Write-Host "`nUser-secrets anbarındakı mövcud konfiqurasiya açarları yoxlanılır..." -ForegroundColor Cyan
$finalSecrets = dotnet user-secrets list --project $apiProjectPath 2>&1
$discoveredKeys = @()

foreach ($line in $finalSecrets) {
    if ($line -match "^\s*([^=\s]+)\s*=") {
        $discoveredKeys += $matches[1].Trim()
    }
}

foreach ($k in $discoveredKeys) {
    Write-Host "  [MÖVCUDDUR] $k" -ForegroundColor Green
}

$hasJwt = $discoveredKeys -contains "Jwt:SecretKey"
$hasAdmin = $discoveredKeys -contains "Seed:AdminPassword"
$hasDefault = $discoveredKeys -contains "Seed:DefaultPassword"

if ($hasJwt -and $hasAdmin -and $hasDefault) {
    Write-Host "`n==========================================================" -ForegroundColor Green
    Write-Host "  Uğurlu! Bütün vacib açarlar user-secrets-də quruldu:    " -ForegroundColor Green
    Write-Host "  - Jwt:SecretKey                                         " -ForegroundColor Green
    Write-Host "  - Seed:AdminPassword                                    " -ForegroundColor Green
    Write-Host "  - Seed:DefaultPassword                                  " -ForegroundColor Green
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "`nİndi serveri işə sala bilərsiniz:" -ForegroundColor Cyan
    Write-Host "  dotnet run --project src/Pragma.API" -ForegroundColor White
} else {
    Write-Error "XƏTA: Tələb olunan açarlardan bəziləri çatışmır! (Jwt:SecretKey: $hasJwt, Seed:AdminPassword: $hasAdmin, Seed:DefaultPassword: $hasDefault)"
    exit 1
}
