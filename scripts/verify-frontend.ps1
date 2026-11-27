# Pragma LMS - Frontend Verification Script (G3, G4, G5)
$ErrorActionPreference = "Stop"

Write-Host "=== G3: Node.js Syntax Verification (node --check) ==="
$jsFiles = Get-ChildItem -Path "src/Pragma.API/wwwroot/portal/js" -Recurse -Filter *.js
$jsResults = foreach ($f in $jsFiles) {
    & node --check $f.FullName
    $exitCode = $LASTEXITCODE
    [PSCustomObject]@{
        File = $f.Name
        RelativePath = $f.FullName.Replace((Get-Location).Path + "\", "")
        ExitCode = $exitCode
        Status = if ($exitCode -eq 0) { "VALID" } else { "ERROR" }
    }
}
$jsResults | Format-Table -AutoSize

Write-Host "`n=== G3.b: Inline Scripts in index.html ==="
$indexHtml = Get-Content "src/Pragma.API/wwwroot/portal/index.html" -Raw
$scriptRegex = [regex]'(?si)<script\b(?![^>]*\bsrc=)[^>]*>(.*?)</script>'
$matches = $scriptRegex.Matches($indexHtml)
Write-Host "Found $($matches.Count) inline script block(s)."
$blockIndex = 1
foreach ($match in $matches) {
    $scriptContent = $match.Groups[1].Value.Trim()
    if (-not [string]::IsNullOrWhiteSpace($scriptContent)) {
        $tempFile = [System.IO.Path]::GetTempFileName() + ".js"
        Set-Content -Path $tempFile -Value $scriptContent -Encoding utf8
        & node --check $tempFile
        $exitCode = $LASTEXITCODE
        Remove-Item $tempFile -Force
        Write-Host "Inline Script Block $blockIndex (Length: $($scriptContent.Length) chars): ExitCode=$exitCode ($(if ($exitCode -eq 0) { 'VALID' } else { 'ERROR' }))"
        $blockIndex++
    }
}

Write-Host "`n=== G4: i18n Audit (Keys & Symmetry) ==="
$azPath = "src/Pragma.API/wwwroot/portal/js/i18n/az.js"
$enPath = "src/Pragma.API/wwwroot/portal/js/i18n/en.js"
$ruPath = "src/Pragma.API/wwwroot/portal/js/i18n/ru.js"

function Get-I18nKeys($path) {
    $c = Get-Content $path -Raw
    $keys = @()
    $inDict = $false
    foreach ($line in ($c -split "`r?`n")) {
        if ($line -match 'window\.PragmaI18n\.[a-z]+\s*=') {
            $inDict = $true
            continue
        }
        if ($inDict -and $line -match '^\s*\};\s*$') {
            break
        }
        if ($inDict -and $line -match '^\s*([a-zA-Z0-9_]+)\s*:\s*["'']') {
            $keys += $matches[1]
        }
    }
    return ($keys | Select-Object -Unique)
}

$azKeys = Get-I18nKeys $azPath
$enKeys = Get-I18nKeys $enPath
$ruKeys = Get-I18nKeys $ruPath

Write-Host "Total Dictionary Keys in az.js: $($azKeys.Count)"
Write-Host "Total Dictionary Keys in en.js: $($enKeys.Count)"
Write-Host "Total Dictionary Keys in ru.js: $($ruKeys.Count)"

# 1. Symmetry verification across languages
$diffAzEn = Compare-Object $azKeys $enKeys
$diffAzRu = Compare-Object $azKeys $ruKeys
$diffEnRu = Compare-Object $enKeys $ruKeys

$hasSymmetryError = $false
if ($diffAzEn) {
    Write-Host "ERROR: Key difference between AZ and EN ($($diffAzEn.Count) keys)" -ForegroundColor Red
    $diffAzEn | ForEach-Object { Write-Host "  $($_.SideIndicator) $($_.InputObject)" }
    $hasSymmetryError = $true
} else {
    Write-Host "Difference AZ vs EN: 0 (Identical sets)"
}

if ($diffAzRu) {
    Write-Host "ERROR: Key difference between AZ and RU ($($diffAzRu.Count) keys)" -ForegroundColor Red
    $diffAzRu | ForEach-Object { Write-Host "  $($_.SideIndicator) $($_.InputObject)" }
    $hasSymmetryError = $true
} else {
    Write-Host "Difference AZ vs RU: 0 (Identical sets)"
}

if ($diffEnRu) {
    Write-Host "ERROR: Key difference between EN and RU ($($diffEnRu.Count) keys)" -ForegroundColor Red
    $diffEnRu | ForEach-Object { Write-Host "  $($_.SideIndicator) $($_.InputObject)" }
    $hasSymmetryError = $true
} else {
    Write-Host "Difference EN vs RU: 0 (Identical sets)"
}

if ($hasSymmetryError) {
    Write-Host "FAIL: i18n translation key sets are not symmetric across languages!" -ForegroundColor Red
    exit 1
}

# 2. Template and module usage audit
$tRegex = [regex]'\bt\(\s*[\''\"]([a-zA-Z0-9_]+)[\''\"]\s*\)'
$usedKeys = @()
$sourceFiles = @("src/Pragma.API/wwwroot/portal/index.html") + (Get-ChildItem "src/Pragma.API/wwwroot/portal/js" -Recurse -Filter *.js | Select-Object -ExpandProperty FullName)
foreach ($file in $sourceFiles) {
    $content = Get-Content $file -Raw
    foreach ($m in $tRegex.Matches($content)) {
        $usedKeys += $m.Groups[1].Value
    }
}
$usedKeys = $usedKeys | Select-Object -Unique
Write-Host "Total unique t('...') calls across portal: $($usedKeys.Count)"

$missingInAz = $usedKeys | Where-Object { $azKeys -notcontains $_ }
$missingInEn = $usedKeys | Where-Object { $enKeys -notcontains $_ }
$missingInRu = $usedKeys | Where-Object { $ruKeys -notcontains $_ }

$hasMissingError = $false
if ($missingInAz.Count -gt 0) {
    Write-Host "ERROR: Missing keys in az.js ($($missingInAz.Count)): $($missingInAz -join ', ')" -ForegroundColor Red
    $hasMissingError = $true
} else {
    Write-Host "Missing keys in az.js: 0 (All used keys present)"
}

if ($missingInEn.Count -gt 0) {
    Write-Host "ERROR: Missing keys in en.js ($($missingInEn.Count)): $($missingInEn -join ', ')" -ForegroundColor Red
    $hasMissingError = $true
} else {
    Write-Host "Missing keys in en.js: 0 (All used keys present)"
}

if ($missingInRu.Count -gt 0) {
    Write-Host "ERROR: Missing keys in ru.js ($($missingInRu.Count)): $($missingInRu -join ', ')" -ForegroundColor Red
    $hasMissingError = $true
} else {
    Write-Host "Missing keys in ru.js: 0 (All used keys present)"
}

if ($hasMissingError) {
    Write-Host "FAIL: One or more used t('...') keys are missing in language files!" -ForegroundColor Red
    exit 1
}

Write-Host "`n=== G5: Stage 7 Alpine State Properties in pragmaApp ==="
$stage7Properties = @(
    @{ Name = "globalAiOpen (Floating AI Widget Open/Close)"; Pattern = "globalAiOpen\s*:" },
    @{ Name = "globalAiQuestion (AI Question Input)"; Pattern = "globalAiQuestion\s*:" },
    @{ Name = "globalAiLoading (AI Thinking/Spinner)"; Pattern = "globalAiLoading\s*:" },
    @{ Name = "globalAiMessages (AI Chat History Array)"; Pattern = "globalAiMessages\s*:" },
    @{ Name = "isPro (User Pro Subscription Active Flag)"; Pattern = "isPro\s*:" },
    @{ Name = "proDaysRemaining (Pro Days Left Counter)"; Pattern = "proDaysRemaining\s*:" },
    @{ Name = "proExpiresAt (Pro Expiry Timestamp)"; Pattern = "proExpiresAt\s*:" },
    @{ Name = "showProModal (Subscription Upgrade Modal)"; Pattern = "showProModal\s*:" },
    @{ Name = "liveMeetingUrl (Live Conference Room URL)"; Pattern = "liveMeetingUrl\s*:" },
    @{ Name = "showLiveModal (Live Session Popup)"; Pattern = "showLiveModal\s*:" },
    @{ Name = "catalogProFilter (Catalog Pro / Free Filter)"; Pattern = "catalogProFilter\s*:" }
)

foreach ($item in $stage7Properties) {
    $hasProp = $indexHtml -match $item.Pattern
    Write-Host "$($item.Name): $(if ($hasProp) { 'Defined in pragmaApp with initial value' } else { 'MISSING' })"
}
