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

Get-Item $setupPath | Select-Object FullName, Length, LastWriteTime, @{n='FileVersion';e={$_.VersionInfo.FileVersion}}
Get-Item $zipPath | Select-Object FullName, Length, LastWriteTime
Get-Item $sumPath | Select-Object FullName, Length, LastWriteTime
