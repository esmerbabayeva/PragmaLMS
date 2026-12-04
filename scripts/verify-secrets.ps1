# Pragma LMS - Comprehensive Secret & Hardcoded Password Verification Script
$ErrorActionPreference = "Stop"

Write-Host "Executing Comprehensive Secret Security Scan..."

# 1. Verify .env is never tracked in git
$envTracked = git ls-files .env
if (-not [string]::IsNullOrWhiteSpace($envTracked)) {
    Write-Error "ERROR: .env file is tracked by git!"
    exit 1
}

# 2. Gather target files: README, *.md, docs/**, Postman *.json, src/**/*.cs, tests/**/*.cs, *.http, *.html, *.json, *.yml, *.ps1
$scanFiles = Get-ChildItem -Path . -Recurse -File -Include *.md,*.json,*.cs,*.http,*.html,*.yml,*.yaml,*.ps1 |
    Where-Object {
        $_.FullName -notmatch '[\\/](\.git|bin|obj|node_modules|TestResults|build_out|test_out)[\\/]' -and
        $_.FullName -notmatch '[\\/]\.claude[\\/]worktrees([\\/]|$)' -and
        $_.Name -ne 'openapi-v1.json'
    }

$legacyAdminPattern = ('Pragma' + 'Admin')
$legacyDefaultPattern = ('Password' + '123')

foreach ($f in $scanFiles) {
    $lines = Get-Content -Path $f.FullName -ErrorAction SilentlyContinue
    if ($null -eq $lines) { continue }

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $lineNum = $i + 1

        # Private keys
        if ($line -match 'BEGIN [A-Z ]*PRIVATE KEY') {
            Write-Error "ERROR: Private key pattern detected in $($f.FullName):$lineNum"
            exit 1
        }

        # Hardcoded JWT Bearer token
        if ($line -match 'Bearer\s+ey[A-Za-z0-9_-]{20,}') {
            Write-Error "ERROR: Hardcoded JWT Bearer token detected in $($f.FullName):$lineNum"
            exit 1
        }

        # Hardcoded Google API key
        if ($line -match 'AIza[0-9A-Za-z-_]{35}') {
            Write-Error "ERROR: Hardcoded Google API key detected in $($f.FullName):$lineNum"
            exit 1
        }

        # Hardcoded legacy demo passwords (excluding CHANGE_ME_ placeholders)
        if (($line -match $legacyAdminPattern -or $line -match $legacyDefaultPattern) -and ($line -notmatch 'CHANGE_ME_')) {
            Write-Error "ERROR: Hardcoded legacy demo password pattern detected in $($f.FullName):$lineNum"
            exit 1
        }

        # appsettings*.json checks
        if ($f.Name -like 'appsettings*.json') {
            if ($line -match '"SecretKey"\s*:\s*"([^"]{8,})"' -and $matches[1] -notmatch 'CHANGE_ME') {
                Write-Error "ERROR: Hardcoded SecretKey in $($f.FullName):$lineNum"
                exit 1
            }
            if ($line -match 'Password\s*=\s*([^;"]{4,})' -and $matches[1] -notmatch 'CHANGE_ME') {
                Write-Error "ERROR: Hardcoded SQL password in $($f.FullName):$lineNum"
                exit 1
            }
        }
    }
}

# 3. Check docker-compose.yml for plain passwords
if (Test-Path "docker-compose.yml") {
    $composeContent = Get-Content "docker-compose.yml" -Raw
    foreach ($line in ($composeContent -split "`n")) {
        $trimmed = $line.Trim()
        if ($trimmed -match '^(?:-\s*)?(?:MSSQL_SA_PASSWORD|.*Password)\s*=\s*(.*)$') {
            $val = $matches[1].Trim()
            if (-not $val.StartsWith('${') -and -not $val.StartsWith('CHANGE_ME')) {
                Write-Error "ERROR: Hardcoded password found in docker-compose.yml: $trimmed"
                exit 1
            }
        }
    }
}

Write-Host "Secret Security Scan PASSED: $($scanFiles.Count) files scanned, 0 secrets or hardcoded demo passwords detected."
exit 0
