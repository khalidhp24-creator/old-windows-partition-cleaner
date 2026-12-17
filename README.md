# Old Windows Partition Cleaner

A fast, safe Windows desktop utility for reclaiming disk space from an **old (non-running) Windows partition** without risking your live Windows system drive or losing personal and cloud-synced files.

## Features
- **Tab 1 — Old Windows Partition Cleaner:**
  - Removes `Windows`, `Program Files`, `Program Files (x86)`, `ProgramData`, `$Recycle.Bin`, `Recovery`, `PerfLogs`, `$WINDOWS.~BT`, `$WINDOWS.~WS`, `Windows.old`, `$SysReset`, `$WinREAgent`, `Config.Msi`, `MSOCache`, `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, and inactive user-profile system caches (`AppData`, `NTUSER.DAT`, etc.).
  - Automatically **keeps** personal and synced folders in every user profile: `Desktop`, `Documents`, `Pictures`, `Downloads`, `Music`, `Videos`, `Contacts`, `Saved Games`, `CrossDevice`, `OneDrive*`, `Dropbox*`, `Google Drive*`, `iCloud*`, `My Drive`, `Box`, and any folder carrying a Windows Cloud Files sync-root tag.
- **Tab 2 — Empty & `.INI`-Only Folder Cleaner:**
  - Recursively scans any chosen drive or folder for directories that are empty or contain only `.ini` files (`desktop.ini`, etc.) after cleanup.
- **Tab 3 — Desktop Collector & Tab 4 — About:**
  - Organizes Desktop clutter into a dated collection folder while preserving shortcuts, plus quick access to version metadata, developer support contact, project website, and log directories.
- **Full-Width Static Sponsor Banner (`v1.4.0`):**
  - Clean, zero-SDK, zero-network-on-startup bottom sponsor bar featuring **Google Antigravity**, routed via our [Vercel Sponsor & Ad Redirect Hub](https://oldwincleaner-ads.vercel.app) (`vercel-ads/`).
- **Optional Post-Clean `CHKDSK /F`:**
  - Runs `chkdsk <drive>: /F /X` after cleanup or on demand for secondary partitions.

## Built-In Safety Protections
- **Live System Drive Block:** The active Windows drive (`C:`) and the drive running the application cannot be selected for partition cleanup.
- **NTFS Junction & Symlink Guard:** Never traverses NTFS junctions/reparse symlinks (such as legacy `C:\Users\...` profile junctions) — only removes the link entry itself.
- **Mandatory Dry-Run & Typed Confirmation:** Requires a dry-run scan first and typing `DELETE <DRIVE>` before any permanent deletion starts.
- **Privilege-Based Cleanup & Detailed Logs:** Uses native Win32 long-path (`\\?\`) APIs with `SeBackupPrivilege` / `SeRestorePrivilege` / `SeTakeOwnershipPrivilege`, plus full, `_slow.log` (`>= 5s`), and `_errors.log` grouped summaries.

## Download & Project Website
- **Project Website (Vercel):** https://oldwincleaner-ads.vercel.app/
- **Sponsor Welcome & Request Form:** https://oldwincleaner-ads.vercel.app/sponsor
- **Latest Release (Setup Wizard `.exe`, Portable `.zip`, `SHA256SUMS.txt`):** https://github.com/khalidhp24-creator/old-windows-partition-cleaner/releases/latest
- **Sponsor & Ad Redirect Hub (Vercel):** https://oldwincleaner-ads.vercel.app/hub

## System Requirements
- Windows 10 or Windows 11 (64-bit)
- .NET Framework 4.x (built into Windows 10/11)
- Administrator privileges (required for taking ownership of inactive `Windows` / `WinSxS` / `Program Files` directories)

## Build From Source
```powershell
.\tools\generate-icon.ps1
.\build.ps1
.\build-installer.ps1   # Requires Inno Setup 6 (ISCC.exe)
```

## Author & Support
- **Developer / Publisher:** Khaled Hassan
- **Contact:** khalid.hp24@gmail.com
- **License:** [MIT License](LICENSE)
