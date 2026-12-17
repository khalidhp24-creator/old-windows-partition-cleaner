param(
    [switch]$RebuildApp
)
$ErrorActionPreference = 'Stop'

$src = Join-Path $PSScriptRoot 'src\Program.cs'
$srcText = Get-Content $src -Raw
$ver = ([regex]::Match($srcText, 'public const string Version = "([^"]+)";')).Groups[1].Value
$fileVer = ([regex]::Match($srcText, 'AssemblyFileVersion\("([^"]+)"\)')).Groups[1].Value
if ([string]::IsNullOrWhiteSpace($ver) -or [string]::IsNullOrWhiteSpace($fileVer)) {
    throw "Could not parse Version / AssemblyFileVersion from src\Program.cs"
}

$exeName = "OldWinCleaner_v$ver.exe"
$exePath = Join-Path (Join-Path $PSScriptRoot 'bin') $exeName
if ($RebuildApp -or -not (Test-Path $exePath)) {
    & (Join-Path $PSScriptRoot 'build.ps1') | Out-Null
}
if (-not (Test-Path $exePath)) {
    throw "Missing app executable: $exePath"
}

$isccCandidates = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
)
$iscc = $isccCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "Inno Setup 6 compiler (ISCC.exe) not found. Install via: winget install --exact --id JRSoftware.InnoSetup"
}

$distDir = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $distDir | Out-Null

$issPath = Join-Path $PSScriptRoot 'installer\OldWinCleaner.iss'
& $iscc "/DMyAppVersion=$ver" "/DMyAppFileVer=$fileVer" "/DMyAppExeName=$exeName" $issPath
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE"
}

$setupPath = Join-Path $distDir "OldWinCleaner_Setup_v$ver.exe"
if (-not (Test-Path $setupPath)) {
    throw "Expected installer output not found: $setupPath"
}

# Build Portable ZIP
$zipPath = Join-Path $distDir "OldWinCleaner_Portable_v$ver.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
$stageDir = Join-Path $distDir "_stage_portable_$ver"
if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Force $stageDir | Out-Null
try {
    Copy-Item $exePath (Join-Path $stageDir $exeName)
    Copy-Item (Join-Path $PSScriptRoot 'README.md') (Join-Path $stageDir 'README.md')
    Copy-Item (Join-Path $PSScriptRoot 'LICENSE') (Join-Path $stageDir 'LICENSE')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
} finally {
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
}

# Keep only the latest 3 Setup EXEs and latest 3 Portable ZIPs in dist/
Get-ChildItem $distDir -Filter 'OldWinCleaner_Setup_v*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { Write-Warning ("[LOCKED] " + $_.FullName) }
}
Get-ChildItem $distDir -Filter 'OldWinCleaner_Portable_v*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { Write-Warning ("[LOCKED] " + $_.FullName) }
}

# Generate SHA256SUMS.txt
$sumPath = Join-Path $distDir 'SHA256SUMS.txt'
$sumLines = @()
foreach ($artifact in @($setupPath, $zipPath, $exePath)) {
    $h = (Get-FileHash -Path $artifact -Algorithm SHA256).Hash.ToLowerInvariant()
    $sz = (Get-Item $artifact).Length
    $fn = Split-Path $artifact -Leaf
    $sumLines += "$h  $fn  ($sz bytes)"
}
Set-Content -Path $sumPath -Value $sumLines -Encoding UTF8

# Auto-sync version & installer file sizes across Vercel site files and PAD XML
$siteDir = Join-Path $PSScriptRoot 'vercel-ads'
if (Test-Path $siteDir) {
    $cfgJs = Join-Path $siteDir 'api\config.js'
    if (Test-Path $cfgJs) {
        $cText = Get-Content $cfgJs -Raw -Encoding UTF8
        $cUpdated = [regex]::Replace($cText, 'process\.env\.APP_VERSION \|\| "[0-9]+\.[0-9]+\.[0-9]+"', ('process.env.APP_VERSION || "' + $ver + '"'))
        if ($cUpdated -ne $cText) { [System.IO.File]::WriteAllText($cfgJs, $cUpdated, (New-Object System.Text.UTF8Encoding($false))) }
    }
    Get-ChildItem $siteDir -Filter '*.html' | ForEach-Object {
        $hText = Get-Content $_.FullName -Raw -Encoding UTF8
        $hUpdated = [regex]::Replace($hText, 'v[0-9]+\.[0-9]+\.[0-9]+', ('v' + $ver))
        if ($hUpdated -ne $hText) { [System.IO.File]::WriteAllText($_.FullName, $hUpdated, (New-Object System.Text.UTF8Encoding($false))) }
    }
}

$padPath = Join-Path $PSScriptRoot 'publishing\pad.xml'
if (Test-Path $padPath) {
    $setupBytes = (Get-Item $setupPath).Length
    $setupKB = [int][Math]::Round($setupBytes / 1024.0)
    $setupMB = [Math]::Round($setupBytes / 1048576.0, 2).ToString('0.00', [System.Globalization.CultureInfo]::InvariantCulture)
    $now = Get-Date
    $pText = Get-Content $padPath -Raw -Encoding UTF8
    $pText = [regex]::Replace($pText, '<Program_Version>[^<]+</Program_Version>', "<Program_Version>$ver</Program_Version>")
    $pText = [regex]::Replace($pText, '<Program_Release_Month>[^<]+</Program_Release_Month>', ('<Program_Release_Month>' + $now.ToString('MM') + '</Program_Release_Month>'))
    $pText = [regex]::Replace($pText, '<Program_Release_Day>[^<]+</Program_Release_Day>', ('<Program_Release_Day>' + $now.ToString('dd') + '</Program_Release_Day>'))
    $pText = [regex]::Replace($pText, '<Program_Release_Year>[^<]+</Program_Release_Year>', ('<Program_Release_Year>' + $now.ToString('yyyy') + '</Program_Release_Year>'))
    $pText = [regex]::Replace($pText, '<File_Size_Bytes>[^<]+</File_Size_Bytes>', "<File_Size_Bytes>$setupBytes</File_Size_Bytes>")
    $pText = [regex]::Replace($pText, '<File_Size_K>[^<]+</File_Size_K>', "<File_Size_K>$setupKB</File_Size_K>")
    $pText = [regex]::Replace($pText, '<File_Size_MB>[^<]+</File_Size_MB>', "<File_Size_MB>$setupMB</File_Size_MB>")
    $pText = [regex]::Replace($pText, '/releases/download/v[0-9]+\.[0-9]+\.[0-9]+/', "/releases/download/v$ver/")
    $pText = [regex]::Replace($pText, 'OldWinCleaner_Setup_v[0-9]+\.[0-9]+\.[0-9]+\.exe', "OldWinCleaner_Setup_v$ver.exe")
    $pText = [regex]::Replace($pText, 'OldWinCleaner_Portable_v[0-9]+\.[0-9]+\.[0-9]+\.zip', "OldWinCleaner_Portable_v$ver.zip")
    [System.IO.File]::WriteAllText($padPath, $pText, (New-Object System.Text.UTF8Encoding($false)))
}

Get-Item $setupPath | Select-Object FullName, Length, LastWriteTime, @{n='FileVersion';e={$_.VersionInfo.FileVersion}}
Get-Item $zipPath | Select-Object FullName, Length, LastWriteTime
Get-Item $sumPath | Select-Object FullName, Length, LastWriteTime
