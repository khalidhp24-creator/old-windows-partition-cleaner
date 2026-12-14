# Builds bin\OldWinCleaner_v<version>.exe with the .NET Framework compiler (no SDK needed).
# The version is read from AppInfo.Version in src\Program.cs.
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$src = "$PSScriptRoot\src\Program.cs"
$ver = ([regex]::Match((Get-Content $src -Raw), 'Version = "([^"]+)"')).Groups[1].Value
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out ("OldWinCleaner_v" + $ver + ".exe")
$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
    "/win32manifest:$PSScriptRoot\src\app.manifest"
)
$ico = Join-Path $PSScriptRoot 'src\app.ico'
if (Test-Path $ico) { $cscArgs += "/win32icon:$ico" }
$cscArgs += @(
    '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    "/out:$exe", $src
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Get-ChildItem $out -Filter '*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop }
    catch { Write-Warning ("[LOCKED] Could not prune old build: " + $_.FullName) }
}
Get-Item $exe | Select-Object FullName, Length, LastWriteTime,
    @{n='FileVersion';e={$_.VersionInfo.FileVersion}},
    @{n='ProductVersion';e={$_.VersionInfo.ProductVersion}},
    @{n='CompanyName';e={$_.VersionInfo.CompanyName}}
