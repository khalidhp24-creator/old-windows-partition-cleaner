// Old Windows Partition Cleaner
// Deletes Windows / Program Files / ProgramData / system leftovers and user-profile
// data from an OLD (non-running) Windows partition, keeping personal user folders.
// C# 5 compatible (builds with the .NET Framework csc.exe).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Khalid's Old Windows Partition Cleaner")]
[assembly: AssemblyDescription("Safely deletes Windows, Program Files, ProgramData, and profile junk from an old Windows partition while keeping personal and synced user files.")]
[assembly: AssemblyCompany("Khaled Hassan")]
[assembly: AssemblyProduct("Khalid's Old Windows Partition Cleaner")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Khaled Hassan (khalid.hp24@gmail.com)")]
[assembly: AssemblyVersion("1.5.1.0")]
[assembly: AssemblyInformationalVersion("1.5.1")]
[assembly: AssemblyFileVersion("1.5.1.0")]

namespace DeleteWin
{
    static class AppInfo
    {
        public const string Version = "1.5.1";
        public const string FileVer = "1.5.1.0";
        public const string Channel = "Stable Release";
        public const string Author = "Khaled Hassan";
        public const string Contact = "khalid.hp24@gmail.com";
        public const string ProjectUrl = "https://github.com/khalidhp24-creator/old-windows-partition-cleaner";
        public const string WebsiteUrl = "https://oldwincleaner-ads.vercel.app/";
        public const string BannerUrl = "https://oldwincleaner-ads.vercel.app/go/banner?src=app&v=" + Version;
        public const string SponsorUrl = "https://oldwincleaner-ads.vercel.app/go/sponsor?src=app&v=" + Version;
        public const string Copyright = "Copyright (c) 2026 Khaled Hassan";
        public const string Title = "Khalid's Old Windows Partition Cleaner v" + Version;
    }

    // ---------------------------------------------------------------- Rules
    static class Rules
    {
        // Root-level folders removed entirely.
        public static readonly string[] RootFolders = {
            "Windows", "Program Files", "Program Files (x86)", "ProgramData",
            "$Recycle.Bin", "Recovery", "PerfLogs", "$WINDOWS.~BT", "$WINDOWS.~WS",
            "Windows.old", "$SysReset", "$WinREAgent", "$GetCurrent", "Config.Msi",
            "MSOCache", "OneDriveTemp", "Documents and Settings"
        };

        // Root-level files removed.
        public static readonly string[] RootFiles = {
            "pagefile.sys", "hiberfil.sys", "swapfile.sys", "DumpStack.log",
            "DumpStack.log.tmp", "bootmgr", "BOOTNXT", "BOOTSECT.BAK"
        };

        // Kept inside every user profile (case-insensitive), including CrossDevice and cloud-synced folders.
        public static readonly string[] KeepInProfile = {
            "Desktop", "Documents", "Pictures", "Downloads", "Music", "Videos",
            "Contacts", "Saved Games", "CrossDevice", "My Drive", "Box", "Box Sync"
        };

        public static readonly string[] KeepProfilePrefixes = {
            "OneDrive", "CrossDevice", "Dropbox", "Google Drive", "GoogleDrive",
            "iCloud", "Nextcloud", "ownCloud", "MEGA", "Proton Drive",
            "SynologyDrive", "pCloud", "Creative Cloud Files"
        };

        public static bool IsKeptProfileEntry(string name)
        {
            foreach (string k in KeepInProfile)
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string p in KeepProfilePrefixes)
                if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---- Desktop Collector rules
        public const string DesktopCollectionPrefix = "_Desktop_Collected_";

        public static readonly string[] ShortcutExtensions = {
            ".lnk", ".url", ".website", ".appref-ms", ".pif"
        };

        public static bool IsDesktopShortcut(string fileName)
        {
            foreach (string ext in ShortcutExtensions)
                if (fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsDesktopSystemFile(string fileName)
        {
            return string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "thumbs.db", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPastDesktopCollectionFolder(string dirName)
        {
            if (string.IsNullOrEmpty(dirName)) return false;
            if (!dirName.StartsWith(DesktopCollectionPrefix, StringComparison.OrdinalIgnoreCase)) return false;
            int pLen = DesktopCollectionPrefix.Length;
            if (dirName.Length < pLen + 10) return false;
            string d = dirName.Substring(pLen, 10);
            for (int i = 0; i < 10; i++)
            {
                if (i == 4 || i == 7) { if (d[i] != '-') return false; }
                else if (!char.IsDigit(d[i])) return false;
            }
            return dirName.Length == pLen + 10 || dirName[pLen + 10] == '_';
        }

        public static string GetNextCollectionFolderName(string desktopDir, DateTime today)
        {
            string baseName = DesktopCollectionPrefix + today.ToString("yyyy-MM-dd");
            string p = Path.Combine(desktopDir, baseName);
            if (!Directory.Exists(p) && !File.Exists(p)) return baseName;
            for (int n = 2; n < 10000; n++)
            {
                string cand = baseName + "_" + n;
                string cp = Path.Combine(desktopDir, cand);
                if (!Directory.Exists(cp) && !File.Exists(cp)) return cand;
            }
            return baseName + "_" + today.ToString("HHmmss");
        }
    }

    // ---------------------------------------------------------------- Native
    static class Native
    {
        public const uint FILE_ATTRIBUTE_READONLY = 0x1;
        public const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFileW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool RemoveDirectoryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetFileAttributesW(string path, uint attrs);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint GetFileAttributesW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool MoveFileW(string existingPath, string newPath);

        // ---- privilege-based delete / ACL override (no icacls, no full-tree walks)
        const uint DELETE = 0x00010000, FILE_WRITE_ATTRIBUTES = 0x0100, WRITE_DAC = 0x00040000, WRITE_OWNER = 0x00080000;
        const uint FILE_SHARE_ALL = 7, OPEN_EXISTING = 3;
        const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
        public const uint IO_REPARSE_TAG_CLOUD = 0x9000001A, IO_REPARSE_TAG_CLOUD_MASK = 0x0000F000;
        const uint FSCTL_DELETE_REPARSE_POINT = 0x000900AC;
        const int FileBasicInfo = 0, FileDispositionInfo = 4, FileDispositionInfoEx = 21;
        const int SE_FILE_OBJECT = 1;
        const uint OWNER_SECURITY_INFORMATION = 1, DACL_SECURITY_INFORMATION = 4;

        [StructLayout(LayoutKind.Sequential)]
        struct FILE_BASIC_INFO { public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime; public uint FileAttributes; }
        [StructLayout(LayoutKind.Sequential)]
        struct REPARSE_DATA_HEADER { public uint ReparseTag; public ushort ReparseDataLength, Reserved; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(IntPtr hFile, int infoClass, ref FILE_BASIC_INFO info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(IntPtr hFile, int infoClass, ref uint info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint code, ref REPARSE_DATA_HEADER inBuf, uint inSize, IntPtr outBuf, uint outSize, out uint bytesReturned, IntPtr overlapped);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint SetNamedSecurityInfoW(string name, int type, uint info, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr proc, uint access, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool LookupPrivilegeValueW(string sys, string name, out long luid);
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct TOKEN_PRIVILEGES { public uint Count; public long Luid; public uint Attr; }
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES p, uint len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        public static bool IsCloudReparseTag(uint tag)
        {
            return (tag & ~IO_REPARSE_TAG_CLOUD_MASK) == IO_REPARSE_TAG_CLOUD;
        }

        // True for junctions/symlinks/mount points; false for Cloud Files folders/placeholders (0x9000x01A).
        public static bool IsLink(uint attr, uint reparseTag)
        {
            if ((attr & FILE_ATTRIBUTE_REPARSE_POINT) == 0) return false;
            return !IsCloudReparseTag(reparseTag);
        }

        public static uint GetReparseTag(string longPath)
        {
            WIN32_FIND_DATA fd;
            string p = longPath.EndsWith("\\") ? longPath.TrimEnd('\\') : longPath;
            IntPtr h = FindFirstFileW(p, out fd);
            if (h == INVALID_HANDLE_VALUE) return 0;
            FindClose(h);
            return (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0 ? fd.dwReserved0 : 0;
        }

        // Removes Cloud Filter reparse point when an explicitly targeted system/temp cloud folder must be removed.
        public static void StripCloudReparse(string longPath, uint tag)
        {
            if (!IsCloudReparseTag(tag)) return;
            IntPtr h = CreateFileW(longPath, FILE_WRITE_ATTRIBUTES, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (h == INVALID_HANDLE_VALUE)
            {
                Unlock(longPath);
                h = CreateFileW(longPath, FILE_WRITE_ATTRIBUTES, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                    FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            }
            if (h == INVALID_HANDLE_VALUE) return;
            try
            {
                var bi = new FILE_BASIC_INFO { FileAttributes = FILE_ATTRIBUTE_NORMAL };
                SetFileInformationByHandle(h, FileBasicInfo, ref bi, (uint)Marshal.SizeOf(typeof(FILE_BASIC_INFO)));
                var rp = new REPARSE_DATA_HEADER { ReparseTag = tag, ReparseDataLength = 0, Reserved = 0 };
                uint br;
                DeviceIoControl(h, FSCTL_DELETE_REPARSE_POINT, ref rp, 8, IntPtr.Zero, 0, out br, IntPtr.Zero);
            }
            finally { CloseHandle(h); }
        }

        public static void EnablePrivileges()
        {
            IntPtr tok;
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out tok)) return; // ADJUST_PRIVILEGES|QUERY
            foreach (string n in new[] { "SeBackupPrivilege", "SeRestorePrivilege", "SeTakeOwnershipPrivilege" })
            {
                long luid;
                if (!LookupPrivilegeValueW(null, n, out luid)) continue;
                var tp = new TOKEN_PRIVILEGES { Count = 1, Luid = luid, Attr = 2 };
                AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            CloseHandle(tok);
        }

        // Deletes a file/empty dir/link using SeRestorePrivilege (bypasses ACLs) and preserves Win32 error code.
        public static bool ForceDelete(string longPath, out int err)
        {
            IntPtr h = CreateFileW(longPath, DELETE | FILE_WRITE_ATTRIBUTES, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (h == INVALID_HANDLE_VALUE)
                h = CreateFileW(longPath, DELETE, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                    FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (h == INVALID_HANDLE_VALUE)
            {
                err = Marshal.GetLastWin32Error();
                return false;
            }
            var bi = new FILE_BASIC_INFO { FileAttributes = FILE_ATTRIBUTE_NORMAL };
            SetFileInformationByHandle(h, FileBasicInfo, ref bi, (uint)Marshal.SizeOf(typeof(FILE_BASIC_INFO)));
            uint flags = 0x13; // DELETE | POSIX_SEMANTICS | IGNORE_READONLY_ATTRIBUTE
            bool ok = SetFileInformationByHandle(h, FileDispositionInfoEx, ref flags, 4);
            if (!ok)
            {
                uint disp = 1;
                ok = SetFileInformationByHandle(h, FileDispositionInfo, ref disp, 1);
            }
            err = ok ? 0 : Marshal.GetLastWin32Error();
            CloseHandle(h);
            if (!ok) return false;
            if (GetFileAttributesW(longPath) == 0xFFFFFFFF) return true;
            if (err == 0) err = 145;
            return false;
        }

        static IntPtr adminSid;
        // Makes Administrators owner and sets an empty-restriction DACL on ONE item (non-recursive).
        public static void Unlock(string longPath)
        {
            if (adminSid == IntPtr.Zero)
            {
                var sid = new System.Security.Principal.SecurityIdentifier("S-1-5-32-544");
                byte[] b = new byte[sid.BinaryLength];
                sid.GetBinaryForm(b, 0);
                adminSid = Marshal.AllocHGlobal(b.Length);
                Marshal.Copy(b, 0, adminSid, b.Length);
            }
            SetNamedSecurityInfoW(longPath, SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION, adminSid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            SetNamedSecurityInfoW(longPath, SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        public static string Long(string path)
        {
            return path.StartsWith(@"\\?\") ? path : @"\\?\" + path;
        }
    }

    // ---------------------------------------------------------------- Plan
    class Target
    {
        public string Path;      // normal path, e.g. D:\Windows
        public bool IsDirectory;
        public string Reason;
    }

    class Stats
    {
        public long Files, Dirs, Bytes, Errors;
    }

    class EmptyCandidate
    {
        public string Path;
        public int IniCount;
        public long IniBytes;
    }

    class DesktopItem
    {
        public string FullPath, Name, SkipReason;
        public bool IsDirectory;
        public long Bytes;
    }

    // ---------------------------------------------------------------- Engine
    class Engine
    {
        public volatile bool Cancel;
        public Action<string> Log;
        public Action<Stats, string> Progress;
        readonly Stats stats = new Stats();
        DateTime lastReport = DateTime.MinValue;
        bool dryRun;

        public static List<Target> BuildPlan(string root, out List<string> keptInfo)
        {
            keptInfo = new List<string>();
            var plan = new List<Target>();
            foreach (string d in Rules.RootFolders)
            {
                string p = Path.Combine(root, d);
                if (Exists(p, true)) plan.Add(new Target { Path = p, IsDirectory = true, Reason = "system folder" });
            }
            foreach (string f in Rules.RootFiles)
            {
                string p = Path.Combine(root, f);
                if (Exists(p, false)) plan.Add(new Target { Path = p, IsDirectory = false, Reason = "system file" });
            }

            string users = Path.Combine(root, "Users");
            if (Exists(users, true))
            {
                foreach (var prof in List(users))
                {
                    string profPath = Path.Combine(users, prof.cFileName);
                    bool profIsDir = (prof.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                    bool profIsLink = Native.IsLink(prof.dwFileAttributes, prof.dwReserved0);
                    if (!profIsDir || profIsLink)
                    {   // desktop.ini, "All Users"/"Default User" junctions, etc.
                        plan.Add(new Target { Path = profPath, IsDirectory = profIsDir, Reason = "Users root item" });
                        continue;
                    }
                    foreach (var e in List(profPath))
                    {
                        string ep = Path.Combine(profPath, e.cFileName);
                        bool isDir = (e.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                        bool isLink = Native.IsLink(e.dwFileAttributes, e.dwReserved0);
                        bool isCloudSyncRoot = isDir &&
                                               (e.dwFileAttributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 &&
                                               Native.IsCloudReparseTag(e.dwReserved0) &&
                                               !string.Equals(e.cFileName, "AppData", StringComparison.OrdinalIgnoreCase);
                        if (isDir && !isLink && (Rules.IsKeptProfileEntry(e.cFileName) || isCloudSyncRoot))
                        {
                            keptInfo.Add(ep);
                            continue;
                        }
                        plan.Add(new Target { Path = ep, IsDirectory = isDir, Reason = "profile data" });
                    }
                }
            }
            return plan;
        }

        public Action<string> SlowLog;
        public const double SlowSeconds = 5.0;

        void TimeIt(string kind, string path, Action work)
        {
            var sw = Stopwatch.StartNew();
            work();
            sw.Stop();
            if (sw.Elapsed.TotalSeconds >= SlowSeconds && SlowLog != null)
                SlowLog(string.Format("{0:HH:mm:ss}  {1,9:0.0}s  {2,-6} {3}", DateTime.Now, sw.Elapsed.TotalSeconds, kind, path));
        }

        class ErrInfo { public string Message; public long Count; public List<string> Samples = new List<string>(); }
        readonly Dictionary<int, ErrInfo> errorCauses = new Dictionary<int, ErrInfo>();

        void ReportErrorCauses()
        {
            var lines = new List<string>();
            lines.Add("==== UNIQUE ERROR CAUSES (" + errorCauses.Count + " distinct, " + stats.Errors.ToString("N0") + " total)");
            var list = new List<KeyValuePair<int, ErrInfo>>(errorCauses);
            list.Sort(delegate(KeyValuePair<int, ErrInfo> a, KeyValuePair<int, ErrInfo> b) { return b.Value.Count.CompareTo(a.Value.Count); });
            foreach (var kv in list)
            {
                lines.Add(string.Format("  {0,10:N0} x  Win32 error {1} (0x{1:X}): {2}", kv.Value.Count, kv.Key, kv.Value.Message));
                foreach (string s in kv.Value.Samples) lines.Add("                 e.g. " + s);
            }
            foreach (string l in lines) { Log(l); if (ErrorLog != null) ErrorLog(l); }
        }
        public Action<string> ErrorLog;

        public Stats Run(List<Target> plan, bool isDryRun)
        {
            DateTime batchStart = DateTime.Now;
            Log("==== BATCH START  " + batchStart.ToString("yyyy-MM-dd HH:mm:ss") + (isDryRun ? "  (dry run)" : "  (DELETE)"));
            if (SlowLog != null) SlowLog("==== BATCH START  " + batchStart.ToString("yyyy-MM-dd HH:mm:ss"));
            Stats s = RunInner(plan, isDryRun);
            DateTime batchEnd = DateTime.Now;
            ReportErrorCauses();
            string fin = "==== BATCH FINISH " + batchEnd.ToString("yyyy-MM-dd HH:mm:ss") +
                         "  duration " + (batchEnd - batchStart).ToString(@"hh\:mm\:ss") + (Cancel ? "  (cancelled)" : "");
            Log(fin);
            if (SlowLog != null) SlowLog(fin);
            return s;
        }

        Stats RunInner(List<Target> plan, bool isDryRun)
        {
            dryRun = isDryRun;
            if (!dryRun) Native.EnablePrivileges();
            foreach (var t in plan)
            {
                if (Cancel) break;
                DateTime ts = DateTime.Now;
                Log((dryRun ? "[SCAN] " : "[DEL ] ") + ts.ToString("HH:mm:ss") + "  " + t.Path + "  (" + t.Reason + ")");
                var tgt = t;
                TimeIt("ITEM", t.Path, delegate
                {
                    if (tgt.IsDirectory) ProcessDir(tgt.Path);
                    else ProcessFile(tgt.Path, null);
                });
                Log("       done in " + (DateTime.Now - ts).TotalSeconds.ToString("0.0") + "s");
            }
            Report(true, "");
            return stats;
        }

        static bool IsProtectedVolumeDir(string name)
        {
            return string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "$Extend", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase);
        }

        public Stats RunEmptyAndIni(string rootPath, bool removeRoot, bool isDryRun, out List<EmptyCandidate> found)
        {
            found = new List<EmptyCandidate>();
            string normRoot = Path.GetFullPath(rootPath);
            string driveRoot = Path.GetPathRoot(normRoot);
            bool isDriveRoot = string.Equals(driveRoot, normRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            normRoot = isDriveRoot ? driveRoot : normRoot.TrimEnd('\\');

            DateTime batchStart = DateTime.Now;
            string mode = isDryRun ? "  (Empty/.INI dry run)" : "  (Empty/.INI DELETE)";
            Log("==== BATCH START  " + batchStart.ToString("yyyy-MM-dd HH:mm:ss") + mode);
            if (SlowLog != null) SlowLog("==== BATCH START  " + batchStart.ToString("yyyy-MM-dd HH:mm:ss") + mode);
            dryRun = isDryRun;
            if (!dryRun) Native.EnablePrivileges();

            var foundList = found;
            TimeIt("TREE", normRoot, delegate
            {
                WalkEmptyOrIni(normRoot, true, isDriveRoot, removeRoot, foundList);
            });
            Report(true, "");
            ReportErrorCauses();
            DateTime batchEnd = DateTime.Now;
            string fin = "==== BATCH FINISH " + batchEnd.ToString("yyyy-MM-dd HH:mm:ss") +
                         "  duration " + (batchEnd - batchStart).ToString(@"hh\:mm\:ss") + (Cancel ? "  (cancelled)" : "");
            Log(fin);
            if (SlowLog != null) SlowLog(fin);
            return stats;
        }

        bool WalkEmptyOrIni(string dir, bool isRoot, bool isDriveRoot, bool removeRoot, List<EmptyCandidate> found)
        {
            if (Cancel) return false;
            string lp = Native.Long(dir);
            uint attr = Native.GetFileAttributesW(lp);
            if (attr == 0xFFFFFFFF) return false;

            uint tag = 0;
            if ((attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
            {
                tag = Native.GetReparseTag(lp);
                if (Native.IsLink(attr, tag)) return false; // never follow or delete junctions/symlinks
            }

            var subDirs = new List<string>();
            var iniFiles = new List<Native.WIN32_FIND_DATA>();
            bool hasOther = false;
            bool anySubRemains = false;

            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileW(lp + @"\*", out fd);
            if (h == Native.INVALID_HANDLE_VALUE)
            {
                int err = Marshal.GetLastWin32Error();
                if (!dryRun && err == 5)
                {
                    Native.Unlock(lp);
                    h = Native.FindFirstFileW(lp + @"\*", out fd);
                    if (h == Native.INVALID_HANDLE_VALUE) err = Marshal.GetLastWin32Error();
                }
                if (h == Native.INVALID_HANDLE_VALUE && err != 2)
                {
                    Log("[SKIP] Unreadable folder (kept): " + dir);
                    return false;
                }
            }

            if (h != Native.INVALID_HANDLE_VALUE)
            {
                try
                {
                    do
                    {
                        if (Cancel) return false;
                        if (fd.cFileName == "." || fd.cFileName == "..") continue;
                        bool isDir = (fd.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                        if (isDir)
                        {
                            if (Native.IsLink(fd.dwFileAttributes, fd.dwReserved0))
                                hasOther = true;
                            else if (isRoot && isDriveRoot && IsProtectedVolumeDir(fd.cFileName))
                                anySubRemains = true;
                            else
                                subDirs.Add(dir.EndsWith("\\") ? dir + fd.cFileName : dir + "\\" + fd.cFileName);
                        }
                        else
                        {
                            if (fd.cFileName.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                                iniFiles.Add(fd);
                            else
                                hasOther = true;
                        }
                    } while (Native.FindNextFileW(h, out fd));
                }
                finally { Native.FindClose(h); }
            }

            foreach (string sub in subDirs)
            {
                if (Cancel) return false;
                string subCopy = sub;
                bool subRemoved = false;
                TimeIt("FOLDER", subCopy, delegate
                {
                    subRemoved = WalkEmptyOrIni(subCopy, false, isDriveRoot, removeRoot, found);
                });
                if (!subRemoved) anySubRemains = true;
            }

            if (Cancel || hasOther || anySubRemains) return false;
            if (Native.IsCloudReparseTag(tag)) return false; // protect Cloud Files sync/placeholder folders
            if (isRoot && (isDriveRoot || !removeRoot)) return false;

            long iniBytes = 0;
            foreach (var ini in iniFiles)
                iniBytes += ((long)ini.nFileSizeHigh << 32) | ini.nFileSizeLow;

            found.Add(new EmptyCandidate { Path = dir, IniCount = iniFiles.Count, IniBytes = iniBytes });

            if (dryRun)
            {
                stats.Files += iniFiles.Count;
                stats.Bytes += iniBytes;
                stats.Dirs++;
                Report(false, dir);
                return true;
            }

            if (Native.IsCloudReparseTag(tag))
            {
                // Keep Cloud Files placeholder/sync directories intact; never strip their cloud metadata here.
                return false;
            }

            foreach (var ini in iniFiles)
            {
                if (Cancel) return false;
                string iniPath = dir.EndsWith("\\") ? dir + ini.cFileName : dir + "\\" + ini.cFileName;
                ProcessFile(iniPath, ini);
                if (Native.GetFileAttributesW(Native.Long(iniPath)) != 0xFFFFFFFF)
                    return false;
            }

            RemoveDir(dir, lp, attr);
            bool gone = Native.GetFileAttributesW(lp) == 0xFFFFFFFF;
            if (gone)
                Log("[RMDIR] " + dir + (iniFiles.Count > 0 ? "  (" + iniFiles.Count + " .ini)" : "  (empty)"));
            return gone;
        }

        public static string DescribeChkdskExit(int code)
        {
            switch (code)
            {
                case 0: return "No errors found";
                case 1: return "Errors found and fixed";
                case 2: return "Disk cleanup performed";
                case 3: return "Could not check disk or fix all errors";
                default: return "Exit code " + code;
            }
        }

        public int RunChkdsk(string volume)
        {
            DateTime chkStart = DateTime.Now;
            string sysNative = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Sysnative\chkdsk.exe");
            string chkdskExe = File.Exists(sysNative) ? sysNative : Path.Combine(Environment.SystemDirectory, "chkdsk.exe");
            Log("==== CHKDSK START  " + chkStart.ToString("yyyy-MM-dd HH:mm:ss") + "  chkdsk.exe " + volume + " /F /X");

            int code = -1;
            object chkLock = new object();
            string lastLine = null;
            try
            {
                var psi = new ProcessStartInfo(chkdskExe, volume + " /F /X")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true
                };
                try
                {
                    var oem = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                    psi.StandardOutputEncoding = oem;
                    psi.StandardErrorEncoding = oem;
                }
                catch { }

                using (var p = Process.Start(psi))
                {
                    DataReceivedEventHandler onData = delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (string.IsNullOrEmpty(e.Data)) return;
                        string trimmed = e.Data.Trim();
                        if (trimmed.Length == 0) return;
                        bool isPercent = trimmed.IndexOf("percent completed", StringComparison.OrdinalIgnoreCase) >= 0;
                        lock (chkLock)
                        {
                            if (isPercent)
                            {
                                Progress(stats, "[CHKDSK " + volume + "] " + trimmed);
                                return;
                            }
                            if (string.Equals(trimmed, lastLine, StringComparison.Ordinal)) return;
                            lastLine = trimmed;
                        }
                        Progress(stats, "[CHKDSK " + volume + "] " + trimmed);
                        Log("[CHKDSK] " + trimmed);
                    };

                    p.OutputDataReceived += onData;
                    p.ErrorDataReceived += onData;
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    try { p.StandardInput.WriteLine("N"); p.StandardInput.Close(); } catch { }

                    bool killed = false;
                    while (!p.WaitForExit(300))
                    {
                        if (Cancel)
                        {
                            killed = true;
                            try { p.Kill(); } catch { }
                            break;
                        }
                    }
                    if (!killed)
                    {
                        p.WaitForExit();
                        code = p.ExitCode;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("[CHKDSK ERROR] " + ex.Message);
            }

            DateTime chkEnd = DateTime.Now;
            string fin = "==== CHKDSK FINISH " + chkEnd.ToString("yyyy-MM-dd HH:mm:ss") +
                         "  duration " + (chkEnd - chkStart).ToString(@"hh\:mm\:ss") +
                         (Cancel ? "  (cancelled)" : "  (" + DescribeChkdskExit(code) + ", exit code " + code + ")");
            Log(fin);
            return code;
        }

        public static void ScanDesktop(string desktopDir, out List<DesktopItem> toCollect, out List<DesktopItem> toSkip)
        {
            toCollect = new List<DesktopItem>();
            toSkip = new List<DesktopItem>();
            foreach (var fd in List(desktopDir))
            {
                string full = Path.Combine(desktopDir, fd.cFileName);
                bool isDir = (fd.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                bool isLink = Native.IsLink(fd.dwFileAttributes, fd.dwReserved0);
                if (isDir)
                {
                    if (isLink)
                        toSkip.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, IsDirectory = true, SkipReason = "LINK/JUNCTION" });
                    else if (Rules.IsPastDesktopCollectionFolder(fd.cFileName))
                        toSkip.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, IsDirectory = true, SkipReason = "PAST COLLECTION" });
                    else
                        toCollect.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, IsDirectory = true });
                }
                else
                {
                    long bytes = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    if (Rules.IsDesktopSystemFile(fd.cFileName))
                        toSkip.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, Bytes = bytes, SkipReason = "SYSTEM" });
                    else if (Rules.IsDesktopShortcut(fd.cFileName))
                        toSkip.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, Bytes = bytes, SkipReason = "SHORTCUT" });
                    else if (isLink)
                        toSkip.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, Bytes = bytes, SkipReason = "SYMLINK" });
                    else
                        toCollect.Add(new DesktopItem { FullPath = full, Name = fd.cFileName, Bytes = bytes });
                }
            }
            toCollect.Sort(delegate(DesktopItem a, DesktopItem b)
            {
                int cmp = a.IsDirectory.CompareTo(b.IsDirectory); // files first, then folders
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            toSkip.Sort(delegate(DesktopItem a, DesktopItem b)
            {
                int cmp = string.Compare(a.SkipReason, b.SkipReason, StringComparison.Ordinal);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        static string GetUniqueDestPath(string destFolder, string name, bool isDir)
        {
            string dest = Path.Combine(destFolder, name);
            if (!File.Exists(dest) && !Directory.Exists(dest)) return dest;
            string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
            string ext = isDir ? "" : Path.GetExtension(name);
            for (int i = 2; i < 10000; i++)
            {
                string cand = Path.Combine(destFolder, stem + " (" + i + ")" + ext);
                if (!File.Exists(cand) && !Directory.Exists(cand)) return cand;
            }
            return Path.Combine(destFolder, stem + "_" + DateTime.Now.ToString("HHmmssfff") + ext);
        }

        public Stats RunDesktopCollect(string desktopDir, string destFolderPath, List<DesktopItem> approvedItems, List<DesktopItem> skippedItems)
        {
            DateTime batchStart = DateTime.Now;
            string hdr = "==== BATCH START  " + batchStart.ToString("yyyy-MM-dd HH:mm:ss") + "  (Desktop Collect -> " + destFolderPath + ")";
            Log(hdr);
            if (SlowLog != null) SlowLog(hdr);

            if (skippedItems != null)
            {
                foreach (var sk in skippedItems)
                    Log("[SKIP] " + sk.Name + (sk.IsDirectory ? "\\" : "") + "  (" + sk.SkipReason + ")");
            }

            if (approvedItems == null || approvedItems.Count == 0)
            {
                Log("Nothing selected to move; destination folder was not created.");
            }
            else
            {
                Directory.CreateDirectory(destFolderPath);
                foreach (var item in approvedItems)
                {
                    if (Cancel) break;
                    string destPath = GetUniqueDestPath(destFolderPath, item.Name, item.IsDirectory);
                    var it = item;
                    TimeIt(item.IsDirectory ? "FOLDER" : "FILE", item.FullPath, delegate
                    {
                        if (Native.MoveFileW(Native.Long(it.FullPath), Native.Long(destPath)))
                        {
                            if (it.IsDirectory) stats.Dirs++;
                            else { stats.Files++; stats.Bytes += it.Bytes; }
                            Log("[MOVE] " + it.FullPath + "  ->  " + destPath);
                        }
                        else
                        {
                            lastErr = Marshal.GetLastWin32Error();
                            Fail(it.FullPath);
                        }
                        Report(false, it.Name);
                    });
                }
            }

            Report(true, "");
            ReportErrorCauses();
            DateTime batchEnd = DateTime.Now;
            string fin = "==== BATCH FINISH " + batchEnd.ToString("yyyy-MM-dd HH:mm:ss") +
                         "  duration " + (batchEnd - batchStart).ToString(@"hh\:mm\:ss") + (Cancel ? "  (cancelled)" : "");
            Log(fin);
            if (SlowLog != null) SlowLog(fin);
            return stats;
        }

        // Grants Administrators ownership/full control (locale-independent SIDs).
        void FixPermissions(string path, bool dir)
        {
            string recurse = dir ? " /T" : "";
            RunTool("icacls.exe", "\"" + path + "\" /setowner *S-1-5-32-544" + recurse + " /C /L /Q");
            RunTool("icacls.exe", "\"" + path + "\" /grant *S-1-5-32-544:F" + recurse + " /C /L /Q");
        }

        void RunTool(string exe, string args)
        {
            try
            {
                Report(true, "Taking ownership: " + args);
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    while (!p.WaitForExit(500))
                        if (Cancel) { try { p.Kill(); } catch { } return; }
                }
            }
            catch (Exception ex) { Log("[WARN] " + exe + " failed: " + ex.Message); }
        }

        // Recursive walk that NEVER follows junctions/symlinks (old profiles contain
        // junctions with absolute targets like C:\Users\... which would hit the live system).
        void ProcessDir(string dir)
        {
            if (Cancel) return;
            string lp = Native.Long(dir);
            uint attr = Native.GetFileAttributesW(lp);
            if (attr != 0xFFFFFFFF && (attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
            {
                uint tag = Native.GetReparseTag(lp);
                if (Native.IsLink(attr, tag))
                {
                    RemoveDir(dir, lp, attr); // remove the link itself only
                    return;
                }
                if (!dryRun && Native.IsCloudReparseTag(tag))
                {
                    Native.StripCloudReparse(lp, tag);
                    attr = Native.GetFileAttributesW(lp);
                }
            }

            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileW(lp + @"\*", out fd);
            if (h == Native.INVALID_HANDLE_VALUE && !dryRun && Marshal.GetLastWin32Error() == 5)
            {   // folder unreadable: take ownership of this folder only, then retry
                Native.Unlock(lp);
                h = Native.FindFirstFileW(lp + @"\*", out fd);
            }
            if (h != Native.INVALID_HANDLE_VALUE)
            {
                try
                {
                    do
                    {
                        if (Cancel) return;
                        if (fd.cFileName == "." || fd.cFileName == "..") continue;
                        string child = dir + "\\" + fd.cFileName;
                        bool isDir = (fd.dwFileAttributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                        bool isLink = Native.IsLink(fd.dwFileAttributes, fd.dwReserved0);
                        if (isDir && isLink) RemoveDir(child, Native.Long(child), fd.dwFileAttributes);
                        else if (isDir) { string c = child; TimeIt("FOLDER", c, delegate { ProcessDir(c); }); }
                        else
                        {
                            var sw = Stopwatch.StartNew();
                            ProcessFile(child, fd);
                            if (sw.Elapsed.TotalSeconds >= SlowSeconds && SlowLog != null)
                                SlowLog(string.Format("{0:HH:mm:ss}  {1,9:0.0}s  {2,-6} {3}", DateTime.Now, sw.Elapsed.TotalSeconds, "FILE", child));
                        }
                    } while (Native.FindNextFileW(h, out fd));
                }
                finally { Native.FindClose(h); }
            }
            RemoveDir(dir, lp, attr);
        }

        void RemoveDir(string dir, string lp, uint attr)
        {
            stats.Dirs++;
            if (!dryRun)
            {
                if (attr != 0xFFFFFFFF && (attr & Native.FILE_ATTRIBUTE_READONLY) != 0)
                    Native.SetFileAttributesW(lp, Native.FILE_ATTRIBUTE_NORMAL);
                if (!Native.RemoveDirectoryW(lp) && !Retry(lp, true)) Fail(dir);
            }
            Report(false, dir);
        }

        void ProcessFile(string file, Native.WIN32_FIND_DATA? fdOpt)
        {
            string lp = Native.Long(file);
            long size = 0;
            if (fdOpt.HasValue)
                size = ((long)fdOpt.Value.nFileSizeHigh << 32) | fdOpt.Value.nFileSizeLow;
            else
            {
                Native.WIN32_FIND_DATA fd;
                IntPtr h = Native.FindFirstFileW(lp, out fd);
                if (h != Native.INVALID_HANDLE_VALUE)
                {
                    size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    Native.FindClose(h);
                }
            }
            stats.Files++;
            stats.Bytes += size;
            if (!dryRun)
            {
                if (fdOpt.HasValue && (fdOpt.Value.dwFileAttributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 &&
                    Native.IsCloudReparseTag(fdOpt.Value.dwReserved0))
                    Native.StripCloudReparse(lp, fdOpt.Value.dwReserved0);
                Native.SetFileAttributesW(lp, Native.FILE_ATTRIBUTE_NORMAL);
                if (!Native.DeleteFileW(lp) && !Retry(lp, false)) Fail(file);
            }
            Report(false, file);
        }

        int lastErr;
        // Called only when a normal delete failed: strip cloud reparse tag if any, privilege delete, then unlock + retry.
        bool Retry(string lp, bool isDir)
        {
            int origErr = Marshal.GetLastWin32Error();
            if (origErr == 2 || origErr == 3) return true; // already gone
            uint tag = Native.GetReparseTag(lp);
            if (Native.IsCloudReparseTag(tag)) Native.StripCloudReparse(lp, tag);
            int forceErr;
            if (Native.ForceDelete(lp, out forceErr)) return true;
            Native.Unlock(lp);
            Native.SetFileAttributesW(lp, Native.FILE_ATTRIBUTE_NORMAL);
            if (isDir ? Native.RemoveDirectoryW(lp) : Native.DeleteFileW(lp)) return true;
            int retryErr = Marshal.GetLastWin32Error();
            if (retryErr == 2 || retryErr == 3) return true;
            if (Native.ForceDelete(lp, out forceErr)) return true;
            lastErr = retryErr != 0 ? retryErr : (forceErr != 0 ? forceErr : origErr);
            return false;
        }

        void Fail(string path)
        {
            int err = lastErr;
            stats.Errors++;
            ErrInfo ei;
            if (!errorCauses.TryGetValue(err, out ei))
            {
                ei = new ErrInfo { Message = new Win32Exception(err).Message };
                errorCauses[err] = ei;
            }
            ei.Count++;
            if (ei.Samples.Count < 5) ei.Samples.Add(path);
            Log("[FAIL] " + path + " : " + new Win32Exception(err).Message);
        }

        void Report(bool force, string current)
        {
            if (!force && (DateTime.Now - lastReport).TotalMilliseconds < 150) return;
            lastReport = DateTime.Now;
            Progress(stats, current);
        }

        static bool Exists(string path, bool dir)
        {
            uint a = Native.GetFileAttributesW(Native.Long(path));
            if (a == 0xFFFFFFFF) return false;
            return ((a & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) == dir;
        }

        static List<Native.WIN32_FIND_DATA> List(string dir)
        {
            var list = new List<Native.WIN32_FIND_DATA>();
            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileW(Native.Long(dir) + @"\*", out fd);
            if (h == Native.INVALID_HANDLE_VALUE) return list;
            try
            {
                do { if (fd.cFileName != "." && fd.cFileName != "..") list.Add(fd); }
                while (Native.FindNextFileW(h, out fd));
            }
            finally { Native.FindClose(h); }
            return list;
        }
    }

    // ---------------------------------------------------------------- Theme & Custom Skinned Controls (v1.5.0)
    enum PillStyle { FrostedGray, PrimaryAzure, DangerCoral, SoftSky, WhiteFrost }
    enum TimerVisualState { Idle, Active, Completed }

    static class UiTheme
    {
        public static readonly Color BgTop = Color.FromArgb(232, 243, 255);
        public static readonly Color BgMid = Color.FromArgb(243, 247, 252);
        public static readonly Color BgBottom = Color.FromArgb(248, 250, 252);
        public static readonly Color CardBorder = Color.FromArgb(203, 213, 225);
        public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);
        public static readonly Color TextSecondary = Color.FromArgb(71, 85, 105);
        public static readonly Color TerminalBg = Color.FromArgb(15, 23, 42);
        public static readonly Color TerminalBorder = Color.FromArgb(30, 41, 59);
        public static readonly Color DotDanger = Color.FromArgb(239, 68, 68);
        public static readonly Color DotSafe = Color.FromArgb(16, 185, 129);
        public static readonly Color DotAzure = Color.FromArgb(37, 99, 235);

        public static Color Lerp(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            int ar = a.A + (int)((b.A - a.A) * t);
            int rr = a.R + (int)((b.R - a.R) * t);
            int gr = a.G + (int)((b.G - a.G) * t);
            int br = a.B + (int)((b.B - a.B) * t);
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, ar)),
                Math.Max(0, Math.Min(255, rr)),
                Math.Max(0, Math.Min(255, gr)),
                Math.Max(0, Math.Min(255, br)));
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (r.Width <= 0f || r.Height <= 0f)
            {
                path.AddRectangle(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), Math.Max(1f, r.Height)));
                return path;
            }
            float maxR = Math.Min(r.Width, r.Height) / 2f;
            float rad = Math.Max(1f, Math.Min(radius, maxR));
            float d = rad * 2f;
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static Panel Spacer(int height)
        {
            var p = new Panel();
            p.Dock = DockStyle.Top;
            p.Height = height;
            p.BackColor = Color.Transparent;
            return p;
        }
    }

    class PillButton : Control, IButtonControl
    {
        PillStyle pillStyle;
        DialogResult dialogResult;
        bool isDefault;
        bool hovered;
        bool pressed;
        float hoverT;
        float pressT;
        System.Windows.Forms.Timer animTimer;

        public PillStyle Style
        {
            get { return pillStyle; }
            set { pillStyle = value; Invalidate(); }
        }

        public DialogResult DialogResult
        {
            get { return dialogResult; }
            set { dialogResult = value; }
        }

        public PillButton(string text, PillStyle style, int width, int height)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable |
                     ControlStyles.StandardClick, true);
            BackColor = Color.Transparent;
            Text = text;
            pillStyle = style;
            Size = new Size(width, height);
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 8, 0);

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 16;
            animTimer.Tick += delegate
            {
                float targetH = (hovered && Enabled) ? 1f : 0f;
                float targetP = (pressed && Enabled) ? 1f : 0f;
                hoverT += (targetH - hoverT) * 0.28f;
                pressT += (targetP - pressT) * 0.35f;
                if (Math.Abs(targetH - hoverT) < 0.015f && Math.Abs(targetP - pressT) < 0.015f)
                {
                    hoverT = targetH;
                    pressT = targetP;
                    animTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) { animTimer.Dispose(); animTimer = null; }
            base.Dispose(disposing);
        }

        public void NotifyDefault(bool value)
        {
            isDefault = value;
            Invalidate();
        }

        public void PerformClick()
        {
            if (CanSelect && Enabled) OnClick(EventArgs.Empty);
        }

        void StartAnim()
        {
            if (animTimer != null && !animTimer.Enabled) animTimer.Start();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled) { hovered = false; pressed = false; }
            StartAnim();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            StartAnim();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                pressed = true;
                StartAnim();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed)
            {
                pressed = false;
                StartAnim();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            base.OnClick(e);
            if (dialogResult != DialogResult.None)
            {
                Form f = FindForm();
                if (f != null) f.DialogResult = dialogResult;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                pressed = true;
                StartAnim();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                pressed = false;
                StartAnim();
                PerformClick();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float yOff = pressT * 1.0f;
            RectangleF rc = new RectangleF(1.5f, 1.5f + yOff, Width - 3f, Height - 4f);
            if (rc.Width <= 4f || rc.Height <= 4f) return;
            float rad = rc.Height / 2f;

            Color c1, c2, border, fg;
            if (!Enabled)
            {
                if (pillStyle == PillStyle.DangerCoral)
                {
                    c1 = Color.FromArgb(245, 214, 214);
                    c2 = Color.FromArgb(241, 206, 206);
                    border = Color.FromArgb(232, 185, 185);
                    fg = Color.FromArgb(165, 110, 110);
                }
                else
                {
                    c1 = Color.FromArgb(236, 241, 247);
                    c2 = Color.FromArgb(229, 236, 244);
                    border = Color.FromArgb(209, 219, 230);
                    fg = Color.FromArgb(148, 163, 184);
                }
            }
            else if (pillStyle == PillStyle.PrimaryAzure)
            {
                c1 = UiTheme.Lerp(Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216), hoverT);
                c2 = UiTheme.Lerp(Color.FromArgb(56, 189, 248), Color.FromArgb(14, 165, 233), hoverT);
                border = Color.FromArgb(29, 78, 216);
                fg = Color.White;
            }
            else if (pillStyle == PillStyle.DangerCoral)
            {
                c1 = UiTheme.Lerp(Color.FromArgb(220, 38, 38), Color.FromArgb(185, 28, 28), hoverT);
                c2 = UiTheme.Lerp(Color.FromArgb(248, 113, 113), Color.FromArgb(239, 68, 68), hoverT);
                border = Color.FromArgb(185, 28, 28);
                fg = Color.White;
            }
            else if (pillStyle == PillStyle.SoftSky)
            {
                c1 = UiTheme.Lerp(Color.FromArgb(224, 242, 254), Color.FromArgb(186, 230, 253), hoverT);
                c2 = UiTheme.Lerp(Color.FromArgb(240, 249, 255), Color.FromArgb(224, 242, 254), hoverT);
                border = UiTheme.Lerp(Color.FromArgb(125, 211, 252), Color.FromArgb(56, 189, 248), hoverT);
                fg = Color.FromArgb(3, 105, 161);
            }
            else
            {
                c1 = UiTheme.Lerp(Color.FromArgb(255, 255, 255), Color.FromArgb(240, 247, 255), hoverT);
                c2 = UiTheme.Lerp(Color.FromArgb(238, 243, 249), Color.FromArgb(224, 236, 250), hoverT);
                border = UiTheme.Lerp(Color.FromArgb(196, 208, 222), Color.FromArgb(125, 179, 238), hoverT);
                fg = UiTheme.TextPrimary;
            }

            if (Enabled)
            {
                int shAlpha = (int)(18 + hoverT * 22);
                RectangleF shRc = new RectangleF(rc.X, rc.Y + 1.5f, rc.Width, rc.Height);
                using (GraphicsPath shPath = UiTheme.RoundedRect(shRc, rad))
                using (var shBrush = new SolidBrush(Color.FromArgb(shAlpha, 15, 23, 42)))
                    g.FillPath(shBrush, shPath);
            }

            using (GraphicsPath path = UiTheme.RoundedRect(rc, rad))
            {
                using (var br = new LinearGradientBrush(rc, c1, c2, 0f))
                    g.FillPath(br, path);
                using (var pen = new Pen(border, Focused || isDefault ? 1.5f : 1f))
                    g.DrawPath(pen, path);
            }

            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var tb = new SolidBrush(fg))
                g.DrawString(Text, Font, tb, rc, sf);
        }
    }

    class RoundedCard : Panel
    {
        public string HeaderTitle;
        public Color HeaderDotColor = Color.Empty;
        public bool IsDark;
        public float CornerRadius = 11f;

        public RoundedCard(string title, Color dotColor, bool dark)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            HeaderTitle = title;
            HeaderDotColor = dotColor;
            IsDark = dark;
            if (!string.IsNullOrEmpty(title))
                Padding = new Padding(12, 32, 12, 10);
            else
                Padding = new Padding(10, 8, 10, 8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rc = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            if (rc.Width <= 4f || rc.Height <= 4f) return;

            RectangleF sh = new RectangleF(rc.X, rc.Y + 1.5f, rc.Width, rc.Height);
            using (GraphicsPath sp = UiTheme.RoundedRect(sh, CornerRadius))
            using (var sb = new SolidBrush(Color.FromArgb(14, 15, 23, 42)))
                g.FillPath(sb, sp);

            using (GraphicsPath path = UiTheme.RoundedRect(rc, CornerRadius))
            {
                using (var fill = new SolidBrush(IsDark ? UiTheme.TerminalBg : Color.White))
                    g.FillPath(fill, path);
                using (var pen = new Pen(IsDark ? UiTheme.TerminalBorder : UiTheme.CardBorder, 1f))
                    g.DrawPath(pen, path);
            }

            if (!string.IsNullOrEmpty(HeaderTitle))
            {
                float tx = 14f;
                if (HeaderDotColor != Color.Empty)
                {
                    using (var db = new SolidBrush(HeaderDotColor))
                        g.FillEllipse(db, 14f, 12f, 9f, 9f);
                    tx = 29f;
                }
                using (var hf = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold))
                using (var hb = new SolidBrush(UiTheme.TextPrimary))
                    g.DrawString(HeaderTitle, hf, hb, tx, 8f);
            }
        }
    }

    class SafetyBanner : Control
    {
        public string Prefix = "WARNING:";

        public SafetyBanner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Top;
            Height = 36;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rc = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            if (rc.Width <= 4f || rc.Height <= 4f) return;

            using (GraphicsPath p = UiTheme.RoundedRect(rc, 9f))
            {
                using (var br = new LinearGradientBrush(rc, Color.FromArgb(254, 226, 226), Color.FromArgb(254, 242, 242), 0f))
                    g.FillPath(br, p);
                using (var pen = new Pen(Color.FromArgb(252, 165, 165), 1f))
                    g.DrawPath(pen, p);
            }

            // Warning triangle icon
            PointF[] tri = new PointF[]
            {
                new PointF(20f, 9f),
                new PointF(29f, 25f),
                new PointF(11f, 25f)
            };
            using (var tb = new SolidBrush(Color.FromArgb(220, 38, 38)))
                g.FillPolygon(tb, tri);
            using (var ef = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                g.DrawString("!", ef, Brushes.White, 17.2f, 11.5f);

            using (var bf = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var rf = new Font("Segoe UI", 9f, FontStyle.Regular))
            using (var fg = new SolidBrush(Color.FromArgb(185, 28, 28)))
            {
                SizeF psz = g.MeasureString(Prefix, bf);
                g.DrawString(Prefix, bf, fg, 36f, 9f);
                g.DrawString(Text, rf, fg, 36f + psz.Width, 9f);
            }
        }
    }

    class TimerBadge : Control
    {
        TimerVisualState state = TimerVisualState.Idle;
        Color curBg = Color.FromArgb(238, 243, 249);
        Color curBorder = Color.FromArgb(203, 213, 225);
        Color curFg = Color.FromArgb(30, 41, 59);
        Color targetBg = Color.FromArgb(238, 243, 249);
        Color targetBorder = Color.FromArgb(203, 213, 225);
        Color targetFg = Color.FromArgb(30, 41, 59);
        System.Windows.Forms.Timer animTimer;

        public TimerVisualState VisualState
        {
            get { return state; }
            set
            {
                state = value;
                if (state == TimerVisualState.Active)
                {
                    targetBg = Color.FromArgb(254, 226, 226);
                    targetBorder = Color.FromArgb(252, 165, 165);
                    targetFg = Color.FromArgb(185, 28, 28);
                }
                else if (state == TimerVisualState.Completed)
                {
                    targetBg = Color.FromArgb(220, 252, 231);
                    targetBorder = Color.FromArgb(134, 239, 172);
                    targetFg = Color.FromArgb(21, 128, 61);
                }
                else
                {
                    targetBg = Color.FromArgb(238, 243, 249);
                    targetBorder = Color.FromArgb(203, 213, 225);
                    targetFg = Color.FromArgb(30, 41, 59);
                }
                if (animTimer != null && !animTimer.Enabled) animTimer.Start();
            }
        }

        public TimerBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(124, 34);
            Font = new Font("Consolas", 13.5f, FontStyle.Bold);
            Text = "00:00:00";

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 20;
            animTimer.Tick += delegate
            {
                curBg = UiTheme.Lerp(curBg, targetBg, 0.25f);
                curBorder = UiTheme.Lerp(curBorder, targetBorder, 0.25f);
                curFg = UiTheme.Lerp(curFg, targetFg, 0.25f);
                if (Math.Abs(curBg.R - targetBg.R) <= 2 && Math.Abs(curBg.G - targetBg.G) <= 2 && Math.Abs(curFg.R - targetFg.R) <= 2)
                {
                    curBg = targetBg; curBorder = targetBorder; curFg = targetFg;
                    animTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) { animTimer.Dispose(); animTimer = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rc = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            using (GraphicsPath p = UiTheme.RoundedRect(rc, rc.Height / 2f))
            {
                using (var br = new SolidBrush(curBg)) g.FillPath(br, p);
                using (var pen = new Pen(curBorder, 1f)) g.DrawPath(pen, p);
            }
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var fb = new SolidBrush(curFg))
                g.DrawString(Text, Font, fb, rc, sf);
        }
    }

    class PillTabBar : Control
    {
        readonly string[] titles;
        RectangleF[] itemRects;
        int selectedIndex;
        int hoverIndex = -1;
        float animX;
        float animW;
        bool initialized;
        System.Windows.Forms.Timer animTimer;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (value < 0 || value >= titles.Length || value == selectedIndex) return;
                selectedIndex = value;
                if (animTimer != null && !animTimer.Enabled) animTimer.Start();
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public PillTabBar(string[] tabTitles)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Top;
            Height = 38;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
            titles = tabTitles;
            itemRects = new RectangleF[titles.Length];

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 16;
            animTimer.Tick += delegate
            {
                if (selectedIndex >= 0 && selectedIndex < itemRects.Length)
                {
                    RectangleF tr = itemRects[selectedIndex];
                    animX += (tr.X - animX) * 0.30f;
                    animW += (tr.Width - animW) * 0.30f;
                    if (Math.Abs(tr.X - animX) < 0.6f && Math.Abs(tr.Width - animW) < 0.6f)
                    {
                        animX = tr.X;
                        animW = tr.Width;
                        animTimer.Stop();
                    }
                    Invalidate();
                }
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) { animTimer.Dispose(); animTimer = null; }
            base.Dispose(disposing);
        }

        void ComputeLayout(Graphics g)
        {
            float x = 5f;
            float h = Height - 8f;
            for (int i = 0; i < titles.Length; i++)
            {
                SizeF sz = g.MeasureString(titles[i], Font);
                float w = sz.Width + 26f;
                itemRects[i] = new RectangleF(x, 4f, w, h);
                x += w + 4f;
            }
            if (!initialized && itemRects.Length > 0)
            {
                animX = itemRects[selectedIndex].X;
                animW = itemRects[selectedIndex].Width;
                initialized = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < itemRects.Length; i++)
            {
                if (itemRects[i].Contains(e.Location)) { hit = i; break; }
            }
            if (hit != hoverIndex) { hoverIndex = hit; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < itemRects.Length; i++)
            {
                if (itemRects[i].Contains(e.Location))
                {
                    SelectedIndex = i;
                    break;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            ComputeLayout(g);
            float trackW = itemRects.Length > 0 ? itemRects[itemRects.Length - 1].Right + 5f : Width - 2f;
            RectangleF trackRc = new RectangleF(1f, 1f, Math.Min(Width - 2f, trackW), Height - 2f);
            using (GraphicsPath tp = UiTheme.RoundedRect(trackRc, trackRc.Height / 2f))
            {
                using (var tb = new SolidBrush(Color.FromArgb(226, 234, 244)))
                    g.FillPath(tb, tp);
                using (var tpen = new Pen(Color.FromArgb(203, 213, 225), 1f))
                    g.DrawPath(tpen, tp);
            }

            if (hoverIndex >= 0 && hoverIndex != selectedIndex && hoverIndex < itemRects.Length)
            {
                RectangleF hr = itemRects[hoverIndex];
                using (GraphicsPath hp = UiTheme.RoundedRect(hr, hr.Height / 2f))
                using (var hb = new SolidBrush(Color.FromArgb(140, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }

            if (animW > 4f)
            {
                RectangleF ar = new RectangleF(animX, 4f, animW, Height - 8f);
                using (GraphicsPath ap = UiTheme.RoundedRect(ar, ar.Height / 2f))
                {
                    using (var ab = new LinearGradientBrush(ar, Color.FromArgb(219, 234, 254), Color.FromArgb(239, 246, 255), 90f))
                        g.FillPath(ab, ap);
                    using (var apen = new Pen(Color.FromArgb(147, 197, 253), 1.2f))
                        g.DrawPath(apen, ap);
                }
            }

            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var regFont = new Font("Segoe UI", 9f, FontStyle.Regular))
            {
                for (int i = 0; i < titles.Length; i++)
                {
                    bool active = (i == selectedIndex);
                    using (var br = new SolidBrush(active ? Color.FromArgb(29, 78, 216) : Color.FromArgb(51, 65, 85)))
                        g.DrawString(titles[i], active ? Font : regFont, br, itemRects[i], sf);
                }
            }
        }
    }

    class SmoothProgressBar : Control
    {
        ProgressBarStyle style = ProgressBarStyle.Blocks;
        int val;
        float displayVal;
        float marqueePhase;
        System.Windows.Forms.Timer animTimer;

        public ProgressBarStyle Style
        {
            get { return style; }
            set
            {
                style = value;
                EnsureTimer();
                Invalidate();
            }
        }

        public int Value
        {
            get { return val; }
            set
            {
                val = Math.Max(0, Math.Min(100, value));
                EnsureTimer();
                Invalidate();
            }
        }

        public SmoothProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Top;
            Height = 12;

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 20;
            animTimer.Tick += delegate
            {
                if (style == ProgressBarStyle.Marquee)
                {
                    marqueePhase += 0.022f;
                    if (marqueePhase > 1f) marqueePhase -= 1f;
                    Invalidate();
                }
                else
                {
                    displayVal += (val - displayVal) * 0.25f;
                    if (Math.Abs(val - displayVal) < 0.25f)
                    {
                        displayVal = val;
                        animTimer.Stop();
                    }
                    Invalidate();
                }
            };
        }

        void EnsureTimer()
        {
            if (animTimer == null) return;
            if (style == ProgressBarStyle.Marquee || Math.Abs(val - displayVal) > 0.25f)
            {
                if (!animTimer.Enabled) animTimer.Start();
            }
            else
            {
                animTimer.Stop();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) { animTimer.Dispose(); animTimer = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF rc = new RectangleF(1f, 1.5f, Width - 3f, Height - 3f);
            if (rc.Width <= 6f || rc.Height <= 2f) return;
            float rad = rc.Height / 2f;

            using (GraphicsPath tp = UiTheme.RoundedRect(rc, rad))
            {
                using (var tb = new SolidBrush(Color.FromArgb(219, 229, 240)))
                    g.FillPath(tb, tp);

                Region oldClip = g.Clip;
                g.SetClip(tp, CombineMode.Intersect);
                if (style == ProgressBarStyle.Marquee)
                {
                    float segW = Math.Max(140f, rc.Width * 0.38f);
                    float travel = rc.Width + segW;
                    float sx = rc.X - segW + marqueePhase * travel;
                    RectangleF seg = new RectangleF(sx, rc.Y, segW, rc.Height);
                    using (GraphicsPath sp = UiTheme.RoundedRect(seg, rad))
                    using (var sb = new LinearGradientBrush(seg, Color.FromArgb(37, 99, 235), Color.FromArgb(56, 189, 248), 0f))
                        g.FillPath(sb, sp);
                }
                else if (displayVal > 0.4f)
                {
                    float fw = Math.Max(rc.Height, rc.Width * (displayVal / 100f));
                    RectangleF fillRc = new RectangleF(rc.X, rc.Y, fw, rc.Height);
                    using (GraphicsPath fp = UiTheme.RoundedRect(fillRc, rad))
                    using (var fb = new LinearGradientBrush(fillRc, Color.FromArgb(37, 99, 235), Color.FromArgb(56, 189, 248), 0f))
                        g.FillPath(fb, fp);
                }
                g.Clip = oldClip;

                using (var pen = new Pen(Color.FromArgb(196, 208, 222), 1f))
                    g.DrawPath(pen, tp);
            }
        }
    }

    // ---------------------------------------------------------------- UI
    class MainForm : Form
    {
        TimerBadge lblTimer;
        System.Windows.Forms.Timer clock;
        System.Windows.Forms.Timer tabAnimTimer;
        int tabSlideOffset;
        Panel activeTabPanel;
        Panel[] tabPages;
        DateTime deleteStart;
        string currentLogPath;
        ComboBox cboDrive;
        SafetyBanner lblWarn;
        Label lblStatus;
        PillTabBar tabs;
        ListBox lstDelete, lstKeep, lstEmpty, lstDeskCollect, lstDeskSkip;
        PillButton btnRefresh, btnScan, btnDelete, btnCancel, btnChkdskNow;
        CheckBox chkAutoChkdsk;
        TextBox txtEmptyPath, txtDesktopPath;
        Label lblDeskDest;
        PillButton btnBrowseFolder, btnUseDrive, btnEmptyScan, btnEmptyDelete, btnEmptyCancel;
        PillButton btnDeskBrowse, btnMyDesktop, btnDeskScan, btnDeskCollect, btnDeskOpenLast;
        CheckBox chkRemoveRoot;
        SmoothProgressBar bar;
        TextBox txtLog;
        Engine engine;
        bool scanned;
        string scannedRoot;
        bool emptyScanned;
        string emptyScannedPath;
        bool emptyScannedRemoveRoot;
        long emptyFoundCount, emptyFoundIniCount;
        string lastCollectedFolder;
        StreamWriter logFile;

        public MainForm()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = AppInfo.Title;
            Font = new Font("Segoe UI", 9f);
            ForeColor = UiTheme.TextPrimary;
            BackColor = UiTheme.BgMid;
            Size = new Size(1024, 864);
            MinimumSize = new Size(950, 700);
            Padding = new Padding(14, 12, 14, 10);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // ---- Top Control Card
            var topWrap = new RoundedCard(null, Color.Empty, false)
            {
                Dock = DockStyle.Top, Height = 52, Padding = new Padding(12, 8, 12, 8), CornerRadius = 12f
            };
            var top = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false, Padding = new Padding(0, 2, 0, 0)
            };
            top.Controls.Add(new Label
            {
                Text = "Target drive:", AutoSize = true, Margin = new Padding(2, 6, 6, 0),
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold), ForeColor = UiTheme.TextPrimary
            });
            cboDrive = new ComboBox
            {
                Width = 248, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.System,
                BackColor = Color.FromArgb(241, 245, 249), Margin = new Padding(0, 3, 10, 0)
            };
            cboDrive.SelectedIndexChanged += delegate
            {
                scanned = false; btnDelete.Enabled = false; Preview();
                var di = cboDrive.SelectedItem as DriveItem;
                if (di != null && txtEmptyPath != null && string.IsNullOrWhiteSpace(txtEmptyPath.Text))
                    txtEmptyPath.Text = di.Root;
            };
            top.Controls.Add(cboDrive);
            btnRefresh = new PillButton("Refresh", PillStyle.FrostedGray, 82, 30);
            btnRefresh.Click += delegate { LoadDrives(); };
            top.Controls.Add(btnRefresh);
            chkAutoChkdsk = new CheckBox
            {
                Text = "CHKDSK /F after delete/remove", Checked = true, AutoSize = true,
                Margin = new Padding(8, 6, 10, 0), ForeColor = UiTheme.TextPrimary
            };
            top.Controls.Add(chkAutoChkdsk);
            btnChkdskNow = new PillButton("CHKDSK /F Now", PillStyle.SoftSky, 136, 30);
            btnChkdskNow.Click += delegate { StartChkdskOnly(); };
            top.Controls.Add(btnChkdskNow);

            lblTimer = new TimerBadge { Dock = DockStyle.Right };
            topWrap.Controls.Add(top);
            topWrap.Controls.Add(lblTimer);

            clock = new System.Windows.Forms.Timer { Interval = 500 };
            clock.Tick += delegate { lblTimer.Text = (DateTime.Now - deleteStart).ToString(@"hh\:mm\:ss"); };

            // ---- Safety Warning Pill Bar
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            lblWarn = new SafetyBanner
            {
                Text = "The running system drive " + sys.TrimEnd('\\') + " is protected and cannot be selected. Deletion is PERMANENT."
            };

            // ---- Animated Segmented Pill Tab Bar + Smooth Transition Host
            tabs = new PillTabBar(new string[]
            {
                "1. Old Windows Cleaner",
                "2. Empty & .INI Folders",
                "3. Desktop Collector",
                "4. About"
            });

            var tabHost = new Panel
            {
                Dock = DockStyle.Top, Height = 308, BackColor = Color.Transparent
            };

            // ---- Tab 1: Old Windows Partition Cleaner
            var tabPartition = new Panel { BackColor = Color.Transparent };
            var lists = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0)
            };
            lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53f));
            lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47f));
            var gDel = new RoundedCard("Will be DELETED", UiTheme.DotDanger, false)
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 7, 0)
            };
            lstDelete = new ListBox
            {
                Dock = DockStyle.Fill, HorizontalScrollbar = true, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.2f), BackColor = Color.White, ForeColor = UiTheme.TextPrimary
            };
            gDel.Controls.Add(lstDelete);

            var gKeep = new RoundedCard("Will be KEPT (per user profile)", UiTheme.DotSafe, false)
            {
                Dock = DockStyle.Fill, Margin = new Padding(7, 0, 0, 0)
            };
            lstKeep = new ListBox
            {
                Dock = DockStyle.Fill, HorizontalScrollbar = true, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.2f), BackColor = Color.White, ForeColor = UiTheme.TextPrimary
            };
            gKeep.Controls.Add(lstKeep);
            lists.Controls.Add(gDel, 0, 0);
            lists.Controls.Add(gKeep, 1, 0);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent
            };
            btnScan = new PillButton("Scan (Dry Run)", PillStyle.PrimaryAzure, 138, 34);
            btnScan.Click += delegate { Start(true); };
            btnDelete = new PillButton("Delete...", PillStyle.DangerCoral, 118, 34) { Enabled = false };
            btnDelete.Click += delegate { Start(false); };
            btnCancel = new PillButton("Cancel", PillStyle.FrostedGray, 102, 34) { Enabled = false };
            btnCancel.Click += delegate { if (engine != null) engine.Cancel = true; };
            buttons.Controls.AddRange(new Control[] { btnScan, btnDelete, btnCancel });
            tabPartition.Controls.Add(lists);
            tabPartition.Controls.Add(buttons);

            // ---- Tab 2: Empty & .INI-Only Folder Cleaner
            var tabEmpty = new Panel { BackColor = Color.Transparent, Visible = false };
            var emptyTop = new RoundedCard(null, Color.Empty, false)
            {
                Dock = DockStyle.Top, Height = 46, Padding = new Padding(12, 7, 12, 7)
            };
            var emptyTopFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false
            };
            emptyTopFlow.Controls.Add(new Label
            {
                Text = "Drive or folder:", AutoSize = true, Margin = new Padding(0, 6, 6, 0),
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
            });
            txtEmptyPath = new TextBox
            {
                Width = 310, Margin = new Padding(0, 4, 8, 0), BackColor = Color.FromArgb(248, 250, 252)
            };
            txtEmptyPath.TextChanged += delegate { emptyScanned = false; btnEmptyDelete.Enabled = false; };
            emptyTopFlow.Controls.Add(txtEmptyPath);
            btnBrowseFolder = new PillButton("Browse...", PillStyle.FrostedGray, 88, 28);
            btnBrowseFolder.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select a drive or folder tree to scan for empty and .ini-only folders";
                    if (Directory.Exists(txtEmptyPath.Text)) dlg.SelectedPath = txtEmptyPath.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtEmptyPath.Text = dlg.SelectedPath;
                }
            };
            emptyTopFlow.Controls.Add(btnBrowseFolder);
            btnUseDrive = new PillButton("Use Target Drive", PillStyle.SoftSky, 132, 28);
            btnUseDrive.Click += delegate
            {
                var di = cboDrive.SelectedItem as DriveItem;
                if (di != null) txtEmptyPath.Text = di.Root;
            };
            emptyTopFlow.Controls.Add(btnUseDrive);
            chkRemoveRoot = new CheckBox
            {
                Text = "Remove target folder too if empty", AutoSize = true, Margin = new Padding(6, 6, 0, 0)
            };
            chkRemoveRoot.CheckedChanged += delegate { emptyScanned = false; btnEmptyDelete.Enabled = false; };
            emptyTopFlow.Controls.Add(chkRemoveRoot);
            emptyTop.Controls.Add(emptyTopFlow);

            var gEmpty = new RoundedCard("Empty & .INI-Only Folders to Remove (run Dry-Run Scan first)", UiTheme.DotAzure, false)
            {
                Dock = DockStyle.Fill
            };
            lstEmpty = new ListBox
            {
                Dock = DockStyle.Fill, HorizontalScrollbar = true, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9f), BackColor = Color.White, ForeColor = UiTheme.TextPrimary
            };
            gEmpty.Controls.Add(lstEmpty);

            var emptyButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent
            };
            btnEmptyScan = new PillButton("Scan Empty / .INI (Dry Run)", PillStyle.PrimaryAzure, 200, 34);
            btnEmptyScan.Click += delegate { StartEmpty(true); };
            btnEmptyDelete = new PillButton("Remove Empty / .INI...", PillStyle.DangerCoral, 184, 34) { Enabled = false };
            btnEmptyDelete.Click += delegate { StartEmpty(false); };
            btnEmptyCancel = new PillButton("Cancel", PillStyle.FrostedGray, 102, 34) { Enabled = false };
            btnEmptyCancel.Click += delegate { if (engine != null) engine.Cancel = true; };
            emptyButtons.Controls.AddRange(new Control[] { btnEmptyScan, btnEmptyDelete, btnEmptyCancel });

            tabEmpty.Controls.Add(gEmpty);
            tabEmpty.Controls.Add(UiTheme.Spacer(8));
            tabEmpty.Controls.Add(emptyButtons);
            tabEmpty.Controls.Add(emptyTop);

            // ---- Tab 3: Desktop Collector
            var tabDesktop = new Panel { BackColor = Color.Transparent, Visible = false };
            var deskTop = new RoundedCard(null, Color.Empty, false)
            {
                Dock = DockStyle.Top, Height = 46, Padding = new Padding(12, 7, 12, 7)
            };
            var deskTopFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false
            };
            deskTopFlow.Controls.Add(new Label
            {
                Text = "Desktop folder:", AutoSize = true, Margin = new Padding(0, 6, 6, 0),
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
            });
            txtDesktopPath = new TextBox
            {
                Width = 280, Margin = new Padding(0, 4, 8, 0), BackColor = Color.FromArgb(248, 250, 252),
                Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };
            txtDesktopPath.TextChanged += delegate { PreviewDesktop(false); };
            deskTopFlow.Controls.Add(txtDesktopPath);
            btnDeskBrowse = new PillButton("Browse...", PillStyle.FrostedGray, 88, 28);
            btnDeskBrowse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select the Windows Desktop folder to organize";
                    if (Directory.Exists(txtDesktopPath.Text)) dlg.SelectedPath = txtDesktopPath.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtDesktopPath.Text = dlg.SelectedPath;
                }
            };
            deskTopFlow.Controls.Add(btnDeskBrowse);
            btnMyDesktop = new PillButton("My Desktop", PillStyle.SoftSky, 106, 28);
            btnMyDesktop.Click += delegate
            {
                txtDesktopPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                PreviewDesktop(true);
            };
            deskTopFlow.Controls.Add(btnMyDesktop);
            lblDeskDest = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(29, 78, 216),
                Margin = new Padding(8, 6, 0, 0),
                Text = "New folder: " + Rules.DesktopCollectionPrefix + DateTime.Now.ToString("yyyy-MM-dd")
            };
            deskTopFlow.Controls.Add(lblDeskDest);
            deskTop.Controls.Add(deskTopFlow);

            var deskLists = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent
            };
            deskLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            deskLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            var gDeskCol = new RoundedCard("Will be COLLECTED (Files moved; Folders confirm)", UiTheme.DotAzure, false)
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 7, 0)
            };
            lstDeskCollect = new ListBox
            {
                Dock = DockStyle.Fill, HorizontalScrollbar = true, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9f), BackColor = Color.White, ForeColor = UiTheme.TextPrimary
            };
            gDeskCol.Controls.Add(lstDeskCollect);
            var gDeskSkip = new RoundedCard("Will be SKIPPED (Shortcuts & Past Collections)", UiTheme.DotSafe, false)
            {
                Dock = DockStyle.Fill, Margin = new Padding(7, 0, 0, 0)
            };
            lstDeskSkip = new ListBox
            {
                Dock = DockStyle.Fill, HorizontalScrollbar = true, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9f), BackColor = Color.White, ForeColor = UiTheme.TextPrimary
            };
            gDeskSkip.Controls.Add(lstDeskSkip);
            deskLists.Controls.Add(gDeskCol, 0, 0);
            deskLists.Controls.Add(gDeskSkip, 1, 0);

            var deskButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent
            };
            btnDeskScan = new PillButton("Scan Desktop", PillStyle.FrostedGray, 128, 34);
            btnDeskScan.Click += delegate { PreviewDesktop(true); };
            btnDeskCollect = new PillButton("Collect to Dated Folder...", PillStyle.PrimaryAzure, 198, 34) { Enabled = false };
            btnDeskCollect.Click += delegate { StartDesktopCollect(); };
            btnDeskOpenLast = new PillButton("Open Collected Folder", PillStyle.SoftSky, 178, 34) { Enabled = false };
            btnDeskOpenLast.Click += delegate
            {
                if (!string.IsNullOrEmpty(lastCollectedFolder) && Directory.Exists(lastCollectedFolder))
                    try { Process.Start("explorer.exe", "\"" + lastCollectedFolder + "\""); } catch { }
            };
            deskButtons.Controls.AddRange(new Control[] { btnDeskScan, btnDeskCollect, btnDeskOpenLast });

            tabDesktop.Controls.Add(deskLists);
            tabDesktop.Controls.Add(UiTheme.Spacer(8));
            tabDesktop.Controls.Add(deskButtons);
            tabDesktop.Controls.Add(deskTop);

            // ---- Tab 4: About
            var tabAbout = new Panel { BackColor = Color.Transparent, Visible = false };
            var aboutWrap = new RoundedCard(null, Color.Empty, false)
            {
                Dock = DockStyle.Fill, Padding = new Padding(18)
            };

            var picIcon = new PictureBox
            {
                Location = new Point(22, 22), Size = new Size(64, 64),
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White
            };
            try
            {
                using (var rawIco = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                {
                    if (rawIco != null)
                        using (var hiIco = new Icon(rawIco, 64, 64))
                            picIcon.Image = hiIco.ToBitmap();
                }
            }
            catch { }

            var aboutRight = new Panel
            {
                Location = new Point(104, 18), Size = new Size(850, 265),
                BackColor = Color.White, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            var titleRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, Height = 36, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.White
            };
            titleRow.Controls.Add(new Label
            {
                Text = "Khalid's Old Windows Partition Cleaner", AutoSize = true,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 2, 10, 0)
            });
            titleRow.Controls.Add(new Label
            {
                Text = "STABLE RELEASE  |  v" + AppInfo.Version, AutoSize = true,
                BackColor = Color.FromArgb(219, 234, 254), ForeColor = Color.FromArgb(29, 78, 216),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Padding = new Padding(9, 4, 9, 4), Margin = new Padding(0, 4, 0, 0)
            });

            var lblAboutDesc = new Label
            {
                Dock = DockStyle.Top, Height = 58, Padding = new Padding(0, 4, 0, 0), UseMnemonic = false,
                ForeColor = UiTheme.TextSecondary,
                Text = "Safely removes Windows, Program Files, ProgramData, system leftovers, and profile caches from an inactive Windows partition while protecting your live system drive and personal/synced folders (Desktop, Documents, Pictures, Downloads, Music, Videos, Contacts, Saved Games, CrossDevice, OneDrive, and cloud sync roots)."
            };

            var metaPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = 86, ColumnCount = 2, RowCount = 3, Padding = new Padding(0, 6, 0, 0), BackColor = Color.White
            };
            metaPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
            metaPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            metaPanel.Controls.Add(new Label { Text = "Developer / Publisher:", AutoSize = true, ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 4, 0, 0) }, 0, 0);
            metaPanel.Controls.Add(new Label { Text = AppInfo.Author, AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 3, 0, 0) }, 1, 0);

            metaPanel.Controls.Add(new Label { Text = "Contact / Support:", AutoSize = true, ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 6, 0, 0) }, 0, 1);
            var contactRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.White };
            var lnkContact = new LinkLabel { Text = AppInfo.Contact, AutoSize = true, LinkColor = Color.FromArgb(37, 99, 235), Margin = new Padding(0, 5, 10, 0) };
            lnkContact.LinkClicked += delegate
            {
                try { Process.Start("mailto:" + AppInfo.Contact); }
                catch
                {
                    try { Clipboard.SetText(AppInfo.Contact); } catch { }
                    MessageBox.Show(this, "Contact email copied to clipboard:\r\n" + AppInfo.Contact, "Contact", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            var btnCopyEmail = new PillButton("Copy Email", PillStyle.SoftSky, 92, 24);
            btnCopyEmail.Click += delegate
            {
                try { Clipboard.SetText(AppInfo.Contact); lblStatus.Text = "Copied contact email: " + AppInfo.Contact; }
                catch { }
            };
            contactRow.Controls.Add(lnkContact);
            contactRow.Controls.Add(btnCopyEmail);
            metaPanel.Controls.Add(contactRow, 1, 1);

            metaPanel.Controls.Add(new Label { Text = "Release Info:", AutoSize = true, ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 4, 0, 0) }, 0, 2);
            metaPanel.Controls.Add(new Label
            {
                Text = AppInfo.Copyright + "   |   File Version: " + AppInfo.FileVer + "   |   Channel: " + AppInfo.Channel,
                AutoSize = true, ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 4, 0, 0)
            }, 1, 2);

            var aboutBtns = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 8, 0, 0), BackColor = Color.White };
            var btnOpenLogs = new PillButton("Open Logs Folder", PillStyle.FrostedGray, 142, 30);
            btnOpenLogs.Click += delegate
            {
                try
                {
                    string ld = GetLogsDir();
                    Directory.CreateDirectory(ld);
                    Process.Start("explorer.exe", "\"" + ld + "\"");
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Open Logs", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var btnOpenAppDir = new PillButton("Open App Folder", PillStyle.FrostedGray, 138, 30);
            btnOpenAppDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Application.ExecutablePath) + "\""); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Open App Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var btnGitHub = new PillButton("GitHub Project", PillStyle.FrostedGray, 132, 30);
            btnGitHub.Click += delegate
            {
                try { Process.Start(AppInfo.ProjectUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "GitHub Project", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var btnWebsite = new PillButton("Project Website", PillStyle.PrimaryAzure, 138, 30);
            btnWebsite.Click += delegate
            {
                try { Process.Start(AppInfo.WebsiteUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Project Website", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var btnSponsorAbout = new PillButton("Sponsor / Partner", PillStyle.SoftSky, 144, 30);
            btnSponsorAbout.Click += delegate
            {
                try { Process.Start(AppInfo.SponsorUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Sponsor / Partner", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            aboutBtns.Controls.AddRange(new Control[] { btnOpenLogs, btnOpenAppDir, btnGitHub, btnWebsite, btnSponsorAbout });

            aboutRight.Controls.Add(aboutBtns);
            aboutRight.Controls.Add(metaPanel);
            aboutRight.Controls.Add(lblAboutDesc);
            aboutRight.Controls.Add(titleRow);

            aboutWrap.Controls.Add(picIcon);
            aboutWrap.Controls.Add(aboutRight);
            tabAbout.Controls.Add(aboutWrap);

            tabPages = new Panel[] { tabPartition, tabEmpty, tabDesktop, tabAbout };
            foreach (var pg in tabPages)
            {
                pg.SetBounds(0, 0, tabHost.ClientSize.Width, tabHost.ClientSize.Height);
                tabHost.Controls.Add(pg);
            }
            activeTabPanel = tabPartition;
            tabHost.Resize += delegate
            {
                foreach (var pg in tabPages)
                    pg.SetBounds(pg == activeTabPanel ? tabSlideOffset : 0, 0, tabHost.ClientSize.Width, tabHost.ClientSize.Height);
            };

            tabAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            tabAnimTimer.Tick += delegate
            {
                if (activeTabPanel == null) { tabAnimTimer.Stop(); return; }
                tabSlideOffset = (int)(tabSlideOffset * 0.60f);
                if (Math.Abs(tabSlideOffset) <= 1)
                {
                    tabSlideOffset = 0;
                    tabAnimTimer.Stop();
                }
                activeTabPanel.SetBounds(tabSlideOffset, 0, tabHost.ClientSize.Width, tabHost.ClientSize.Height);
            };

            tabs.SelectedIndexChanged += delegate
            {
                int idx = tabs.SelectedIndex;
                for (int i = 0; i < tabPages.Length; i++)
                    tabPages[i].Visible = (i == idx);
                activeTabPanel = tabPages[idx];
                tabSlideOffset = 18;
                activeTabPanel.SetBounds(tabSlideOffset, 0, tabHost.ClientSize.Width, tabHost.ClientSize.Height);
                tabAnimTimer.Start();
            };

            // ---- Progress Bar, Status Line, Dark Rounded Log Console & Sponsor Banner
            bar = new SmoothProgressBar();
            lblStatus = new Label
            {
                Dock = DockStyle.Top, Height = 24, Padding = new Padding(2, 4, 0, 0),
                BackColor = Color.Transparent, ForeColor = UiTheme.TextSecondary,
                Text = "Select a drive, then run a dry-run scan."
            };

            var logCard = new RoundedCard(null, Color.Empty, true)
            {
                Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10), CornerRadius = 11f
            };
            txtLog = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                ReadOnly = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.2f),
                BackColor = UiTheme.TerminalBg, ForeColor = Color.FromArgb(226, 232, 240)
            };
            logCard.Controls.Add(txtLog);

            var banner = new SponsorBanner();

            Controls.Add(logCard);
            Controls.Add(banner);
            Controls.Add(lblStatus);
            Controls.Add(bar);
            Controls.Add(UiTheme.Spacer(8));
            Controls.Add(tabHost);
            Controls.Add(UiTheme.Spacer(10));
            Controls.Add(tabs);
            Controls.Add(UiTheme.Spacer(10));
            Controls.Add(lblWarn);
            Controls.Add(UiTheme.Spacer(8));
            Controls.Add(topWrap);

            LoadDrives();
            PreviewDesktop(false);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Rectangle rc = ClientRectangle;
            if (rc.Width <= 0 || rc.Height <= 0) { base.OnPaintBackground(e); return; }
            Graphics g = e.Graphics;
            using (var bg = new LinearGradientBrush(rc, UiTheme.BgTop, UiTheme.BgBottom, 118f))
            {
                var cb = new ColorBlend(3);
                cb.Colors = new Color[] { UiTheme.BgTop, UiTheme.BgMid, UiTheme.BgBottom };
                cb.Positions = new float[] { 0f, 0.52f, 1f };
                bg.InterpolationColors = cb;
                g.FillRectangle(bg, rc);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var arcPen = new Pen(Color.FromArgb(35, 147, 197, 253), 1.4f))
            {
                g.DrawArc(arcPen, rc.Width * 0.28f, -180f, rc.Width * 0.85f, rc.Height * 0.95f, 115f, 130f);
                g.DrawArc(arcPen, -160f, rc.Height * 0.25f, rc.Width * 0.72f, rc.Height * 0.95f, -35f, 115f);
            }
        }

        void LoadDrives()
        {
            cboDrive.Items.Clear();
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    if (string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase)) continue;
                    bool hasWin = File.Exists(Path.Combine(d.Name, @"Windows\System32\config\SYSTEM")) ||
                                  Directory.Exists(Path.Combine(d.Name, @"Windows\System32"));
                    string label = string.IsNullOrEmpty(d.VolumeLabel) ? "" : " [" + d.VolumeLabel + "]";
                    cboDrive.Items.Add(new DriveItem
                    {
                        Root = d.Name, HasWindows = hasWin,
                        Text = d.Name + label + (hasWin ? "  (Old Windows detected)" : "  (no Windows folder)")
                    });
                }
                catch { }
            }
            if (cboDrive.Items.Count > 0) cboDrive.SelectedIndex = 0;
            else Preview();
        }

        class DriveItem
        {
            public string Root, Text; public bool HasWindows;
            public override string ToString() { return Text; }
        }

        void Preview()
        {
            lstDelete.Items.Clear(); lstKeep.Items.Clear();
            var di = cboDrive.SelectedItem as DriveItem;
            if (di == null) return;
            List<string> kept;
            var plan = Engine.BuildPlan(di.Root, out kept);
            foreach (var t in plan) lstDelete.Items.Add(t.Path + (t.IsDirectory ? "\\" : ""));
            foreach (var k in kept) lstKeep.Items.Add(k + "\\");
            lblStatus.Text = plan.Count + " top-level items will be deleted, " + kept.Count +
                             " personal folders kept. Run a dry-run scan to see sizes.";
        }

        bool IsSafeTarget(DriveItem di)
        {
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (string.Equals(di.Root, sys, StringComparison.OrdinalIgnoreCase)) return false;
            string self = Path.GetPathRoot(Application.ExecutablePath);
            if (string.Equals(di.Root, self, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "This program is running from " + self + ". Run it from another drive.",
                    "Unsafe", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                return false;
            }
            return true;
        }

        void Start(bool dry)
        {
            var di = cboDrive.SelectedItem as DriveItem;
            if (di == null || !IsSafeTarget(di)) return;

            if (!dry)
            {
                if (!scanned || scannedRoot != di.Root) { MessageBox.Show(this, "Run a dry-run scan first."); return; }
                if (!di.HasWindows &&
                    MessageBox.Show(this, di.Root + " does not look like a Windows partition. Continue anyway?",
                        "Warning", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                string expected = "DELETE " + di.Root.Substring(0, 1).ToUpperInvariant();
                string typed = Prompt("Final confirmation",
                    "This PERMANENTLY deletes the listed items on " + di.Root + "\r\n" +
                    "Personal & synced folders (Desktop, Documents, Pictures, CrossDevice, OneDrive, ...) are kept.",
                    expected);
                if (typed == null || typed.Trim() != expected) { lblStatus.Text = "Deletion cancelled."; return; }
            }

            List<string> kept;
            var plan = Engine.BuildPlan(di.Root, out kept);
            txtLog.Clear();
            OpenLogFile(dry ? "scan_" : "delete_");
            SetBusy(true);
            if (!dry)
            {
                deleteStart = DateTime.Now;
                lblTimer.VisualState = TimerVisualState.Active;
                lblTimer.Text = "00:00:00";
                clock.Start();
            }
            bar.Style = ProgressBarStyle.Marquee;

            engine = new Engine();
            engine.Log = AppendLog;
            engine.SlowLog = WriteSlow;
            engine.ErrorLog = delegate(string l) { if (errFile != null) try { errFile.WriteLine(l); } catch { } };
            engine.Progress = delegate(Stats s, string cur)
            {
                string msg = (dry ? "Scanned " : "Deleted ") + s.Files.ToString("N0") + " files, " +
                             s.Dirs.ToString("N0") + " folders - " + FormatBytes(s.Bytes) +
                             (s.Errors > 0 ? " - " + s.Errors + " errors" : "") +
                             (cur.Length > 0 ? "   " + Shorten(cur) : "");
                BeginInvoke((Action)delegate { lblStatus.Text = msg; });
            };

            var th = new Thread(delegate()
            {
                Stats result = null; Exception error = null;
                int chkExit = -2; string chkVol = null;
                bool autoChk = !dry && chkAutoChkdsk.Checked;
                try
                {
                    result = engine.Run(plan, dry);
                    if (autoChk && !engine.Cancel)
                    {
                        string reason;
                        if (CanRunChkdskOnVolume(di.Root, out chkVol, out reason))
                            chkExit = engine.RunChkdsk(chkVol);
                        else
                            AppendLog("[CHKDSK] " + reason);
                    }
                }
                catch (Exception ex) { error = ex; }
                BeginInvoke((Action)delegate { Finished(dry, di.Root, result, error, chkExit, chkVol); });
            });
            th.IsBackground = true;
            th.Start();
        }

        void Finished(bool dry, string root, Stats s, Exception error, int chkExit, string chkVol)
        {
            bar.Style = ProgressBarStyle.Blocks;
            bar.Value = error == null && !engine.Cancel ? 100 : 0;
            SetBusy(false);
            string summary;
            if (error != null) summary = "Error: " + error.Message;
            else summary = (engine.Cancel ? "CANCELLED. " : "Done. ") +
                           (dry ? "Would delete " : "Deleted ") + s.Files.ToString("N0") + " files, " +
                           s.Dirs.ToString("N0") + " folders, " + FormatBytes(s.Bytes) +
                           (s.Errors > 0 ? ". " + s.Errors + " items failed (see log)." : ".");
            if (chkExit >= 0 && chkVol != null)
                summary += "\r\nCHKDSK " + chkVol + " /F: " + Engine.DescribeChkdskExit(chkExit) + " (exit code " + chkExit + ")";
            lblStatus.Text = summary.Replace("\r\n", "  |  ");
            AppendLog("==== " + summary.Replace("\r\n", " | "));
            CloseLogFile();
            if (!dry)
            {
                clock.Stop();
                TimeSpan total = DateTime.Now - deleteStart;
                lblTimer.Text = total.ToString(@"hh\:mm\:ss");
                lblTimer.VisualState = TimerVisualState.Completed;
                MessageBox.Show(this, summary + "\r\n\r\nTotal time: " + total.ToString(@"hh\:mm\:ss"),
                    "Delete finished", MessageBoxButtons.OK,
                    error != null || s == null || s.Errors > 0 || chkExit >= 3 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                if (currentLogPath != null && File.Exists(currentLogPath))
                    try { Process.Start("notepad.exe", "\"" + currentLogPath + "\""); } catch { }
            }
            if (dry && error == null && !engine.Cancel) { scanned = true; scannedRoot = root; btnDelete.Enabled = true; }
            else if (!dry) { scanned = false; btnDelete.Enabled = false; Preview(); }
        }

        bool CanRunChkdskOnVolume(string pathOrRoot, out string volume, out string reason)
        {
            volume = null;
            reason = null;
            try
            {
                string full = Path.GetFullPath(pathOrRoot);
                volume = Path.GetPathRoot(full).TrimEnd('\\');
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return false;
            }
            string sysVol = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            if (string.Equals(volume, sysVol, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Skipped on running Windows system drive " + volume + ".";
                return false;
            }
            string appVol = Path.GetPathRoot(Application.ExecutablePath).TrimEnd('\\');
            if (string.Equals(volume, appVol, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Skipped because this program is running from " + volume + " (/X dismounts the drive).";
                return false;
            }
            return true;
        }

        void StartChkdskOnly()
        {
            string source = null;
            if (tabs.SelectedIndex == 1 && Directory.Exists(txtEmptyPath.Text))
                source = txtEmptyPath.Text;
            else
            {
                var di = cboDrive.SelectedItem as DriveItem;
                if (di != null) source = di.Root;
            }
            if (string.IsNullOrWhiteSpace(source))
            {
                MessageBox.Show(this, "Select a target drive or folder first.", "No target",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string vol, reason;
            if (!CanRunChkdskOnVolume(source, out vol, out reason))
            {
                MessageBox.Show(this, reason, "Cannot run CHKDSK /F", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                return;
            }

            if (MessageBox.Show(this,
                    "Run CHKDSK " + vol + " /F /X now?\r\n\r\nNote: /X will dismount " + vol + " first if any files are open on it.",
                    "Confirm CHKDSK /F", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            txtLog.Clear();
            OpenLogFile("chkdsk_");
            SetBusy(true);
            deleteStart = DateTime.Now;
            lblTimer.VisualState = TimerVisualState.Active;
            lblTimer.Text = "00:00:00";
            clock.Start();
            bar.Style = ProgressBarStyle.Marquee;

            engine = new Engine();
            engine.Log = AppendLog;
            engine.SlowLog = WriteSlow;
            engine.ErrorLog = delegate(string l) { if (errFile != null) try { errFile.WriteLine(l); } catch { } };
            engine.Progress = delegate(Stats s, string cur)
            {
                string msg = "Running CHKDSK " + vol + " /F ... " + (cur.Length > 0 ? Shorten(cur) : "");
                BeginInvoke((Action)delegate { lblStatus.Text = msg; });
            };

            var th = new Thread(delegate()
            {
                int chkExit = -1; Exception error = null;
                try { chkExit = engine.RunChkdsk(vol); }
                catch (Exception ex) { error = ex; }
                BeginInvoke((Action)delegate
                {
                    bar.Style = ProgressBarStyle.Blocks;
                    bar.Value = error == null && !engine.Cancel ? 100 : 0;
                    SetBusy(false);
                    clock.Stop();
                    TimeSpan total = DateTime.Now - deleteStart;
                    lblTimer.Text = total.ToString(@"hh\:mm\:ss");
                    lblTimer.VisualState = TimerVisualState.Completed;
                    string summary;
                    if (error != null) summary = "Error: " + error.Message;
                    else if (engine.Cancel) summary = "CHKDSK " + vol + " /F CANCELLED.";
                    else summary = "CHKDSK " + vol + " /F finished: " + Engine.DescribeChkdskExit(chkExit) + " (exit code " + chkExit + ").";
                    lblStatus.Text = summary;
                    AppendLog("==== " + summary);
                    CloseLogFile();
                    MessageBox.Show(this, summary + "\r\n\r\nTotal time: " + total.ToString(@"hh\:mm\:ss"),
                        "CHKDSK finished", MessageBoxButtons.OK,
                        error != null || engine.Cancel || chkExit < 0 || chkExit >= 3 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    if (currentLogPath != null && File.Exists(currentLogPath))
                        try { Process.Start("notepad.exe", "\"" + currentLogPath + "\""); } catch { }
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        bool IsSafeEmptyTarget(string rawPath, out string cleanPath)
        {
            cleanPath = null;
            if (string.IsNullOrWhiteSpace(rawPath) || !Directory.Exists(rawPath))
            {
                MessageBox.Show(this, "Please select an existing drive or folder.", "Invalid path",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            cleanPath = Path.GetFullPath(rawPath);
            string norm = cleanPath.TrimEnd('\\');
            string appDir = Path.GetFullPath(Path.GetDirectoryName(Application.ExecutablePath)).TrimEnd('\\');
            if (string.Equals(norm, appDir, StringComparison.OrdinalIgnoreCase) ||
                appDir.StartsWith(norm + "\\", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "Cannot clean the folder where this program is running (" + appDir + ").",
                    "Unsafe", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                return false;
            }
            string sysRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            if (string.Equals(Path.GetPathRoot(cleanPath).TrimEnd('\\'), sysRoot, StringComparison.OrdinalIgnoreCase))
            {
                bool blocked = string.Equals(norm, sysRoot, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(norm, sysRoot + "\\Users", StringComparison.OrdinalIgnoreCase) ||
                               norm.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               norm.EndsWith("\\AppData", StringComparison.OrdinalIgnoreCase);
                if (!blocked && norm.StartsWith(sysRoot + "\\Users\\", StringComparison.OrdinalIgnoreCase))
                {
                    string rem = norm.Substring((sysRoot + "\\Users\\").Length);
                    if (rem.IndexOf('\\') < 0) blocked = true; // C:\Users\<user> root
                }
                if (!blocked)
                {
                    string[] sysDirs = {
                        sysRoot + "\\Windows", sysRoot + "\\Program Files",
                        sysRoot + "\\Program Files (x86)", sysRoot + "\\ProgramData"
                    };
                    foreach (string prot in sysDirs)
                    {
                        if (string.Equals(norm, prot, StringComparison.OrdinalIgnoreCase) ||
                            norm.StartsWith(prot + "\\", StringComparison.OrdinalIgnoreCase) ||
                            prot.StartsWith(norm + "\\", StringComparison.OrdinalIgnoreCase))
                        { blocked = true; break; }
                    }
                }
                if (blocked)
                {
                    MessageBox.Show(this, "Protected Windows / profile system path on " + sysRoot + " cannot be cleaned.",
                        "Protected path", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                    return false;
                }
            }
            return true;
        }

        void StartEmpty(bool dry)
        {
            string targetPath;
            if (!IsSafeEmptyTarget(txtEmptyPath.Text, out targetPath)) return;
            bool removeRoot = chkRemoveRoot.Checked;

            if (!dry)
            {
                if (!emptyScanned || !string.Equals(emptyScannedPath, targetPath, StringComparison.OrdinalIgnoreCase) ||
                    emptyScannedRemoveRoot != removeRoot)
                {
                    MessageBox.Show(this, "Run \"Scan Empty / .INI (Dry Run)\" first for this folder and options.");
                    return;
                }
                if (MessageBox.Show(this,
                        "This will PERMANENTLY remove " + emptyFoundCount.ToString("N0") +
                        " empty / .ini-only folders (" + emptyFoundIniCount.ToString("N0") +
                        " .ini files) under:\r\n" + targetPath + "\r\n\r\nContinue?",
                        "Confirm Empty / .INI Removal", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            else
            {
                lstEmpty.Items.Clear();
            }

            txtLog.Clear();
            OpenLogFile(dry ? "emptyscan_" : "emptyclean_");
            SetBusy(true);
            if (!dry)
            {
                deleteStart = DateTime.Now;
                lblTimer.VisualState = TimerVisualState.Active;
                lblTimer.Text = "00:00:00";
                clock.Start();
            }
            bar.Style = ProgressBarStyle.Marquee;

            engine = new Engine();
            engine.Log = AppendLog;
            engine.SlowLog = WriteSlow;
            engine.ErrorLog = delegate(string l) { if (errFile != null) try { errFile.WriteLine(l); } catch { } };
            engine.Progress = delegate(Stats s, string cur)
            {
                string msg = (dry ? "Scanning... " : "Removed ") + s.Dirs.ToString("N0") + " empty/.ini folders, " +
                             s.Files.ToString("N0") + " .ini files - " + FormatBytes(s.Bytes) +
                             (s.Errors > 0 ? " - " + s.Errors + " errors" : "") +
                             (cur.Length > 0 ? "   " + Shorten(cur) : "");
                BeginInvoke((Action)delegate { lblStatus.Text = msg; });
            };

            var th = new Thread(delegate()
            {
                Stats result = null; Exception error = null; List<EmptyCandidate> found = null;
                int chkExit = -2; string chkVol = null;
                bool autoChk = !dry && chkAutoChkdsk.Checked;
                try
                {
                    result = engine.RunEmptyAndIni(targetPath, removeRoot, dry, out found);
                    if (autoChk && !engine.Cancel)
                    {
                        string reason;
                        if (CanRunChkdskOnVolume(targetPath, out chkVol, out reason))
                            chkExit = engine.RunChkdsk(chkVol);
                        else
                            AppendLog("[CHKDSK] " + reason);
                    }
                }
                catch (Exception ex) { error = ex; }
                BeginInvoke((Action)delegate { FinishedEmpty(dry, targetPath, result, found, error, chkExit, chkVol); });
            });
            th.IsBackground = true;
            th.Start();
        }

        void FinishedEmpty(bool dry, string targetPath, Stats s, List<EmptyCandidate> found, Exception error, int chkExit, string chkVol)
        {
            bar.Style = ProgressBarStyle.Blocks;
            bar.Value = error == null && !engine.Cancel ? 100 : 0;
            SetBusy(false);

            long count = found != null ? found.Count : 0;
            long iniTotal = 0;
            if (found != null)
                foreach (var c in found) iniTotal += c.IniCount;

            if (dry && error == null && !engine.Cancel && found != null)
            {
                lstEmpty.BeginUpdate();
                lstEmpty.Items.Clear();
                int shown = 0;
                foreach (var c in found)
                {
                    string tagText = c.IniCount > 0 ? string.Format("[.INI ONLY ({0} .ini)] ", c.IniCount) : "[EMPTY]              ";
                    string line = tagText + c.Path + (c.Path.EndsWith("\\") ? "" : "\\");
                    if (logFile != null) try { logFile.WriteLine(line); } catch { }
                    if (shown < 10000) { lstEmpty.Items.Add(line); shown++; }
                }
                if (found.Count > 10000)
                    lstEmpty.Items.Add("... (" + (found.Count - 10000).ToString("N0") + " more folders listed in log file)");
                lstEmpty.EndUpdate();
            }

            string summary;
            if (error != null) summary = "Error: " + error.Message;
            else if (dry && !engine.Cancel && count == 0) summary = "Done. No empty or .ini-only folders found.";
            else summary = (engine.Cancel ? "CANCELLED. " : "Done. ") +
                           (dry ? "Found " : "Removed ") + count.ToString("N0") + " empty/.ini-only folders (" +
                           (s != null ? s.Files.ToString("N0") : iniTotal.ToString("N0")) + " .ini files, " +
                           FormatBytes(s != null ? s.Bytes : 0) + ")" +
                           (s != null && s.Errors > 0 ? ". " + s.Errors + " errors (see log)." : ".");
            if (chkExit >= 0 && chkVol != null)
                summary += "\r\nCHKDSK " + chkVol + " /F: " + Engine.DescribeChkdskExit(chkExit) + " (exit code " + chkExit + ")";

            lblStatus.Text = summary.Replace("\r\n", "  |  ");
            AppendLog("==== " + summary.Replace("\r\n", " | "));
            CloseLogFile();

            if (!dry)
            {
                clock.Stop();
                TimeSpan total = DateTime.Now - deleteStart;
                lblTimer.Text = total.ToString(@"hh\:mm\:ss");
                lblTimer.VisualState = TimerVisualState.Completed;
                MessageBox.Show(this, summary + "\r\n\r\nTotal time: " + total.ToString(@"hh\:mm\:ss"),
                    "Remove finished", MessageBoxButtons.OK,
                    error != null || s == null || s.Errors > 0 || chkExit >= 3 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                if (currentLogPath != null && File.Exists(currentLogPath))
                    try { Process.Start("notepad.exe", "\"" + currentLogPath + "\""); } catch { }
                emptyScanned = false;
                btnEmptyDelete.Enabled = false;
            }
            else if (error == null && !engine.Cancel)
            {
                emptyScanned = count > 0;
                emptyScannedPath = targetPath;
                emptyScannedRemoveRoot = chkRemoveRoot.Checked;
                emptyFoundCount = count;
                emptyFoundIniCount = iniTotal;
                btnEmptyDelete.Enabled = emptyScanned;
            }
        }

        enum FolderChoice { MoveOne, MoveAll, SkipOne, SkipAll, Cancel }

        FolderChoice ConfirmDesktopFolderDialog(string folderPath, string destFolderName, int index, int total)
        {
            using (var f = new Form())
            {
                float dpiScale = 1f;
                using (Graphics g = CreateGraphics()) { dpiScale = Math.Max(1f, g.DpiX / 96f); }
                int pad = (int)(16 * dpiScale);
                int contentW = (int)(520 * dpiScale);
                int btnH = (int)(32 * dpiScale);

                f.Text = "Confirm Folder Move (" + index + " of " + total + ")";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.Font = Font;
                f.BackColor = UiTheme.BgMid;
                f.ForeColor = UiTheme.TextPrimary;

                string name = Path.GetFileName(folderPath);
                var lbl = new Label
                {
                    Left = pad, Top = pad, AutoSize = true, UseMnemonic = false,
                    MaximumSize = new Size(contentW, 0),
                    Text = "Move this Desktop folder into  " + destFolderName + " ?\r\n\r\n" +
                           "Folder: " + name + "\r\n" +
                           "Path:   " + folderPath
                };
                f.Controls.Add(lbl);

                int btnTop = lbl.Bottom + (int)(18 * dpiScale);
                int wMove = (int)(104 * dpiScale);
                int wMoveAll = (int)(92 * dpiScale);
                int wSkip = (int)(100 * dpiScale);
                int wSkipAll = (int)(90 * dpiScale);
                int wCancel = (int)(96 * dpiScale);
                int gap = (int)(8 * dpiScale);

                var bMove = new PillButton("Move Folder", PillStyle.PrimaryAzure, wMove, btnH) { Left = pad, Top = btnTop };
                var bMoveAll = new PillButton("Move All", PillStyle.SoftSky, wMoveAll, btnH) { Left = bMove.Right + gap, Top = btnTop };
                var bSkip = new PillButton("Skip Folder", PillStyle.FrostedGray, wSkip, btnH) { Left = bMoveAll.Right + gap, Top = btnTop };
                var bSkipAll = new PillButton("Skip All", PillStyle.FrostedGray, wSkipAll, btnH) { Left = bSkip.Right + gap, Top = btnTop };
                int dialogW = Math.Max(pad * 2 + contentW, bSkipAll.Right + gap + wCancel + pad);
                var bCancel = new PillButton("Cancel", PillStyle.FrostedGray, wCancel, btnH) { Left = dialogW - pad - wCancel, Top = btnTop, DialogResult = DialogResult.Cancel };

                FolderChoice choice = FolderChoice.Cancel;
                bMove.Click += delegate { choice = FolderChoice.MoveOne; f.DialogResult = DialogResult.OK; };
                bMoveAll.Click += delegate { choice = FolderChoice.MoveAll; f.DialogResult = DialogResult.OK; };
                bSkip.Click += delegate { choice = FolderChoice.SkipOne; f.DialogResult = DialogResult.OK; };
                bSkipAll.Click += delegate { choice = FolderChoice.SkipAll; f.DialogResult = DialogResult.OK; };

                f.Controls.AddRange(new Control[] { bMove, bMoveAll, bSkip, bSkipAll, bCancel });
                f.ClientSize = new Size(dialogW, bMove.Bottom + pad);
                f.AcceptButton = bMove;
                f.CancelButton = bCancel;
                return f.ShowDialog(this) == DialogResult.OK ? choice : FolderChoice.Cancel;
            }
        }

        void PreviewDesktop(bool updateStatus)
        {
            if (lstDeskCollect == null || lstDeskSkip == null) return;
            lstDeskCollect.Items.Clear();
            lstDeskSkip.Items.Clear();
            string dir = txtDesktopPath.Text;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                lblDeskDest.Text = "New folder: (invalid Desktop path)";
                btnDeskCollect.Enabled = false;
                btnDeskOpenLast.Enabled = !string.IsNullOrEmpty(lastCollectedFolder) && Directory.Exists(lastCollectedFolder);
                if (updateStatus) lblStatus.Text = "Desktop folder does not exist.";
                return;
            }

            List<DesktopItem> toCollect, toSkip;
            Engine.ScanDesktop(dir, out toCollect, out toSkip);
            string nextName = Rules.GetNextCollectionFolderName(dir, DateTime.Now);
            lblDeskDest.Text = "New folder: " + nextName;

            int files = 0, folders = 0;
            lstDeskCollect.BeginUpdate();
            foreach (var it in toCollect)
            {
                if (it.IsDirectory)
                {
                    folders++;
                    lstDeskCollect.Items.Add("[FOLDER-CONFIRM]  " + it.Name + "\\");
                }
                else
                {
                    files++;
                    lstDeskCollect.Items.Add("[FILE]            " + it.Name + "  (" + FormatBytes(it.Bytes) + ")");
                }
            }
            lstDeskCollect.EndUpdate();

            lstDeskSkip.BeginUpdate();
            string newestPast = null, newestPastName = null;
            foreach (var sk in toSkip)
            {
                lstDeskSkip.Items.Add(string.Format("[{0,-15}] {1}{2}", sk.SkipReason, sk.Name, sk.IsDirectory ? "\\" : ""));
                if (sk.IsDirectory && sk.SkipReason == "PAST COLLECTION")
                {
                    if (newestPastName == null || string.Compare(sk.Name, newestPastName, StringComparison.OrdinalIgnoreCase) > 0)
                    {
                        newestPastName = sk.Name;
                        newestPast = sk.FullPath;
                    }
                }
            }
            lstDeskSkip.EndUpdate();

            btnDeskCollect.Enabled = toCollect.Count > 0;
            if (string.IsNullOrEmpty(lastCollectedFolder) || !Directory.Exists(lastCollectedFolder) ||
                !string.Equals(Path.GetDirectoryName(lastCollectedFolder).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                lastCollectedFolder = newestPast;
            btnDeskOpenLast.Enabled = !string.IsNullOrEmpty(lastCollectedFolder) && Directory.Exists(lastCollectedFolder);

            if (updateStatus)
                lblStatus.Text = "Desktop scan: " + files + " file(s) and " + folders + " folder(s) to collect, " +
                                 toSkip.Count + " item(s) skipped -> " + nextName;
        }

        void StartDesktopCollect()
        {
            string desktopDir = txtDesktopPath.Text;
            if (string.IsNullOrWhiteSpace(desktopDir) || !Directory.Exists(desktopDir))
            {
                MessageBox.Show(this, "Please select an existing Desktop folder.", "Invalid path",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            desktopDir = Path.GetFullPath(desktopDir);

            List<DesktopItem> toCollect, toSkip;
            Engine.ScanDesktop(desktopDir, out toCollect, out toSkip);
            if (toCollect.Count == 0)
            {
                PreviewDesktop(true);
                MessageBox.Show(this, "No non-shortcut files or folders to collect on this Desktop.",
                    "Nothing to collect", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string destFolderName = Rules.GetNextCollectionFolderName(desktopDir, DateTime.Now);
            string destFolderPath = Path.Combine(desktopDir, destFolderName);

            var files = new List<DesktopItem>();
            var folders = new List<DesktopItem>();
            foreach (var it in toCollect)
            {
                if (it.IsDirectory) folders.Add(it);
                else files.Add(it);
            }

            var approved = new List<DesktopItem>(files);
            var skipped = new List<DesktopItem>(toSkip);

            if (folders.Count > 0)
            {
                bool moveAll = false, skipAll = false;
                for (int i = 0; i < folders.Count; i++)
                {
                    var fld = folders[i];
                    if (moveAll) { approved.Add(fld); continue; }
                    if (skipAll)
                    {
                        skipped.Add(new DesktopItem { FullPath = fld.FullPath, Name = fld.Name, IsDirectory = true, SkipReason = "SKIPPED BY USER" });
                        continue;
                    }
                    FolderChoice ch = ConfirmDesktopFolderDialog(fld.FullPath, destFolderName, i + 1, folders.Count);
                    if (ch == FolderChoice.Cancel)
                    {
                        lblStatus.Text = "Desktop collection cancelled.";
                        return;
                    }
                    if (ch == FolderChoice.MoveOne) approved.Add(fld);
                    else if (ch == FolderChoice.MoveAll) { moveAll = true; approved.Add(fld); }
                    else if (ch == FolderChoice.SkipOne)
                        skipped.Add(new DesktopItem { FullPath = fld.FullPath, Name = fld.Name, IsDirectory = true, SkipReason = "SKIPPED BY USER" });
                    else if (ch == FolderChoice.SkipAll)
                    {
                        skipAll = true;
                        skipped.Add(new DesktopItem { FullPath = fld.FullPath, Name = fld.Name, IsDirectory = true, SkipReason = "SKIPPED BY USER" });
                    }
                }
            }

            if (approved.Count == 0)
            {
                MessageBox.Show(this, "No files or folders were selected to move.", "Nothing to move",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (folders.Count == 0)
            {
                if (MessageBox.Show(this,
                        "Move " + files.Count.ToString("N0") + " non-shortcut file(s) from:\r\n" + desktopDir +
                        "\r\n\r\ninto new dated folder:\r\n" + destFolderPath + " ?",
                        "Confirm Desktop Collect", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
            }

            txtLog.Clear();
            OpenLogFile("desktop_collect_");
            SetBusy(true);
            deleteStart = DateTime.Now;
            lblTimer.VisualState = TimerVisualState.Active;
            lblTimer.Text = "00:00:00";
            clock.Start();
            bar.Style = ProgressBarStyle.Marquee;

            engine = new Engine();
            engine.Log = AppendLog;
            engine.SlowLog = WriteSlow;
            engine.ErrorLog = delegate(string l) { if (errFile != null) try { errFile.WriteLine(l); } catch { } };
            engine.Progress = delegate(Stats s, string cur)
            {
                string msg = "Collecting Desktop... moved " + s.Files.ToString("N0") + " files, " +
                             s.Dirs.ToString("N0") + " folders (" + FormatBytes(s.Bytes) + ")" +
                             (s.Errors > 0 ? " - " + s.Errors + " errors" : "") +
                             (cur.Length > 0 ? "   " + Shorten(cur) : "");
                BeginInvoke((Action)delegate { lblStatus.Text = msg; });
            };

            var th = new Thread(delegate()
            {
                Stats result = null; Exception error = null;
                try { result = engine.RunDesktopCollect(desktopDir, destFolderPath, approved, skipped); }
                catch (Exception ex) { error = ex; }
                BeginInvoke((Action)delegate { FinishedDesktopCollect(destFolderPath, result, error); });
            });
            th.IsBackground = true;
            th.Start();
        }

        void FinishedDesktopCollect(string destFolderPath, Stats s, Exception error)
        {
            bar.Style = ProgressBarStyle.Blocks;
            bar.Value = error == null && !engine.Cancel ? 100 : 0;
            SetBusy(false);
            clock.Stop();
            TimeSpan total = DateTime.Now - deleteStart;
            lblTimer.Text = total.ToString(@"hh\:mm\:ss");
            lblTimer.VisualState = TimerVisualState.Completed;

            if (Directory.Exists(destFolderPath))
                lastCollectedFolder = destFolderPath;

            string summary;
            if (error != null) summary = "Error: " + error.Message;
            else summary = (engine.Cancel ? "CANCELLED. " : "Done. ") +
                           "Moved " + s.Files.ToString("N0") + " file(s) and " +
                           s.Dirs.ToString("N0") + " folder(s) (" + FormatBytes(s.Bytes) + ") into " +
                           Path.GetFileName(destFolderPath) +
                           (s.Errors > 0 ? ". " + s.Errors + " errors (see log)." : ".");
            lblStatus.Text = summary;
            AppendLog("==== " + summary);
            CloseLogFile();

            PreviewDesktop(false);
            MessageBox.Show(this, summary + "\r\n\r\nTotal time: " + total.ToString(@"hh\:mm\:ss"),
                "Desktop Collection Finished", MessageBoxButtons.OK,
                error != null || s == null || s.Errors > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            if (currentLogPath != null && File.Exists(currentLogPath))
                try { Process.Start("notepad.exe", "\"" + currentLogPath + "\""); } catch { }
        }

        void SetBusy(bool busy)
        {
            btnScan.Enabled = !busy; btnRefresh.Enabled = !busy; cboDrive.Enabled = !busy;
            chkAutoChkdsk.Enabled = !busy; btnChkdskNow.Enabled = !busy;
            btnCancel.Enabled = busy;
            txtEmptyPath.Enabled = !busy; btnBrowseFolder.Enabled = !busy; btnUseDrive.Enabled = !busy;
            chkRemoveRoot.Enabled = !busy; btnEmptyScan.Enabled = !busy; btnEmptyCancel.Enabled = busy;
            txtDesktopPath.Enabled = !busy; btnDeskBrowse.Enabled = !busy; btnMyDesktop.Enabled = !busy;
            btnDeskScan.Enabled = !busy;
            if (busy) { btnDelete.Enabled = false; btnEmptyDelete.Enabled = false; btnDeskCollect.Enabled = false; btnDeskOpenLast.Enabled = false; }
        }

        static string GetLogsDir()
        {
            string appDir = Path.GetFullPath(Path.GetDirectoryName(Application.ExecutablePath)).TrimEnd('\\');
            string[] pfDirs = {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
            foreach (string pf in pfDirs)
            {
                if (!string.IsNullOrEmpty(pf) &&
                    appDir.StartsWith(pf.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        @"OldWinCleaner\logs");
                }
            }
            return Path.Combine(appDir, "logs");
        }

        void OpenLogFile(string prefix)
        {
            try
            {
                string dir = GetLogsDir();
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, prefix + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
                logFile = new StreamWriter(f, false, Encoding.UTF8);
                currentLogPath = f;
                logFile.AutoFlush = true;
                AppendLog("Log file: " + f);
                string sf = f.Replace(".log", "_slow.log");
                slowFile = new StreamWriter(sf, false, Encoding.UTF8);
                slowFile.AutoFlush = true;
                slowFile.WriteLine("Items (files / folders incl. their contents) that took >= " + Engine.SlowSeconds + " seconds");
                slowFile.WriteLine("Time      Seconds    Type   Path");
                AppendLog("Slow-items log: " + sf);
                errFile = new StreamWriter(f.Replace(".log", "_errors.log"), false, Encoding.UTF8);
                errFile.AutoFlush = true;
            }
            catch { logFile = null; }
        }

        StreamWriter slowFile;
        void WriteSlow(string line)
        {
            lock (logLock) { if (slowFile != null) try { slowFile.WriteLine(line); } catch { } }
            if (!line.StartsWith("====")) AppendLog("[SLOW] " + line);
        }

        void CloseLogFile()
        {
            if (logFile != null) { logFile.Dispose(); logFile = null; }
            lock (logLock) { if (slowFile != null) { slowFile.Dispose(); slowFile = null; } }
            if (errFile != null) { errFile.Dispose(); errFile = null; }
        }
        StreamWriter errFile;

        readonly object logLock = new object();
        readonly StringBuilder pending = new StringBuilder();
        bool flushQueued;

        void AppendLog(string line)
        {
            lock (logLock)
            {
                if (logFile != null) try { logFile.WriteLine(line); } catch { }
                pending.AppendLine(line);
                if (flushQueued) return;
                flushQueued = true;
            }
            BeginInvoke((Action)delegate
            {
                string text;
                lock (logLock) { text = pending.ToString(); pending.Clear(); flushQueued = false; }
                if (txtLog.TextLength > 2000000) txtLog.Clear();
                txtLog.AppendText(text);
            });
        }

        static string Shorten(string s) { return s.Length > 90 ? "..." + s.Substring(s.Length - 87) : s; }

        static string FormatBytes(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString("0.##") + " " + u[i];
        }

        string Prompt(string title, string text, string expectedPhrase)
        {
            using (var f = new Form())
            {
                float dpiScale = 1f;
                using (Graphics g = CreateGraphics()) { dpiScale = Math.Max(1f, g.DpiX / 96f); }
                int pad = (int)(16 * dpiScale);
                int contentW = (int)(440 * dpiScale);

                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.Font = Font;
                f.BackColor = UiTheme.BgMid;
                f.ForeColor = UiTheme.TextPrimary;

                var l = new Label
                {
                    Text = text, Left = pad, Top = pad,
                    AutoSize = true, UseMnemonic = false,
                    MaximumSize = new Size(contentW, 0)
                };
                f.Controls.Add(l);

                var phraseBox = new Panel
                {
                    Left = pad, Top = l.Bottom + (int)(12 * dpiScale),
                    Width = contentW, BackColor = Color.FromArgb(254, 226, 226),
                    Padding = new Padding((int)(10 * dpiScale), (int)(7 * dpiScale), (int)(10 * dpiScale), (int)(7 * dpiScale))
                };
                var phraseLbl = new Label
                {
                    Left = (int)(10 * dpiScale), Top = (int)(7 * dpiScale),
                    AutoSize = true, UseMnemonic = false,
                    MaximumSize = new Size(contentW - (int)(20 * dpiScale), 0),
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(185, 28, 28),
                    Text = "Type   " + expectedPhrase + "   below to continue:"
                };
                phraseBox.Controls.Add(phraseLbl);
                phraseBox.Height = phraseLbl.Bottom + (int)(8 * dpiScale);
                f.Controls.Add(phraseBox);

                var t = new TextBox
                {
                    Left = pad, Top = phraseBox.Bottom + (int)(10 * dpiScale),
                    Width = contentW, BackColor = Color.White,
                    Font = new Font("Consolas", 10.5f, FontStyle.Bold)
                };
                f.Controls.Add(t);

                int btnW = (int)(98 * dpiScale);
                int btnH = (int)(34 * dpiScale);
                int btnGap = (int)(10 * dpiScale);
                int btnTop = t.Bottom + (int)(14 * dpiScale);
                var cancel = new PillButton("Cancel", PillStyle.FrostedGray, btnW, btnH)
                {
                    Left = pad + contentW - btnW, Top = btnTop, DialogResult = DialogResult.Cancel
                };
                var ok = new PillButton("Delete", PillStyle.DangerCoral, btnW, btnH)
                {
                    Left = cancel.Left - btnGap - btnW, Top = btnTop, DialogResult = DialogResult.OK
                };
                f.Controls.Add(ok);
                f.Controls.Add(cancel);

                f.ClientSize = new Size(pad * 2 + contentW, ok.Bottom + pad);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Shown += delegate { t.Focus(); };
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }
    }

    // ---------------------------------------------------------------- Sponsor Banner (v1.5.0 Rounded Cerulean-Azure Skin)
    class SponsorBanner : Control
    {
        bool hover;
        bool hoverSponsor;
        float hoverT;
        System.Windows.Forms.Timer animTimer;
        RectangleF sponsorHitRect = RectangleF.Empty;

        public SponsorBanner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Bottom;
            Height = 82;
            Cursor = Cursors.Hand;

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += delegate
            {
                float target = hover ? 1f : 0f;
                hoverT += (target - hoverT) * 0.25f;
                if (Math.Abs(target - hoverT) < 0.015f)
                {
                    hoverT = target;
                    animTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTimer != null) { animTimer.Dispose(); animTimer = null; }
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            if (animTimer != null && !animTimer.Enabled) animTimer.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over = !sponsorHitRect.IsEmpty && sponsorHitRect.Contains(e.Location);
            if (over != hoverSponsor) { hoverSponsor = over; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            hoverSponsor = false;
            if (animTimer != null && !animTimer.Enabled) animTimer.Start();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            string url = (!sponsorHitRect.IsEmpty && sponsorHitRect.Contains(e.Location))
                ? AppInfo.SponsorUrl
                : AppInfo.BannerUrl;
            try { Process.Start(url); }
            catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Open Link", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF card = new RectangleF(1f, 8f, Width - 3f, Height - 10f);
            if (card.Width <= 10f || card.Height <= 10f) return;

            // Soft drop shadow beneath rounded banner card
            RectangleF sh = new RectangleF(card.X, card.Y + 2f, card.Width, card.Height);
            using (GraphicsPath sp = UiTheme.RoundedRect(sh, 13f))
            using (var sb = new SolidBrush(Color.FromArgb(30, 15, 23, 42)))
                g.FillPath(sb, sp);

            using (GraphicsPath cardPath = UiTheme.RoundedRect(card, 13f))
            {
                using (var bg = new LinearGradientBrush(card, Color.FromArgb(8, 22, 50), Color.FromArgb(37, 118, 232), 10f))
                {
                    var blend = new ColorBlend(4);
                    blend.Colors = new Color[]
                    {
                        Color.FromArgb(8, 20, 46),
                        Color.FromArgb(17, 50, 110),
                        UiTheme.Lerp(Color.FromArgb(29, 88, 190), Color.FromArgb(37, 99, 235), hoverT),
                        UiTheme.Lerp(Color.FromArgb(46, 134, 238), Color.FromArgb(56, 189, 248), hoverT)
                    };
                    blend.Positions = new float[] { 0f, 0.45f, 0.78f, 1f };
                    bg.InterpolationColors = blend;
                    g.FillPath(bg, cardPath);
                }

                Region oldClip = g.Clip;
                g.SetClip(cardPath, CombineMode.Intersect);

                // Luminous planet/orbital light rings on right half (matching v1.5.0 mockup)
                float planetCx = card.Right - 270f;
                float planetCy = card.Y + card.Height * 0.54f;
                using (var glow = new SolidBrush(Color.FromArgb((int)(28 + hoverT * 18), 125, 211, 252)))
                    g.FillEllipse(glow, planetCx - 65f, planetCy - 65f, 130f, 130f);
                using (var ring1 = new Pen(Color.FromArgb((int)(70 + hoverT * 30), 186, 230, 253), 1.4f))
                using (var ring2 = new Pen(Color.FromArgb(42, 224, 242, 254), 1.1f))
                {
                    var st = g.Save();
                    g.TranslateTransform(planetCx, planetCy);
                    g.RotateTransform(-18f);
                    g.DrawEllipse(ring1, -110f, -26f, 220f, 52f);
                    g.DrawEllipse(ring2, -142f, -36f, 284f, 72f);
                    g.Restore(st);
                    g.DrawEllipse(ring2, planetCx - 44f, planetCy - 44f, 88f, 88f);
                }

                g.Clip = oldClip;

                using (var borderPen = new Pen(UiTheme.Lerp(Color.FromArgb(96, 165, 250), Color.FromArgb(147, 197, 253), hoverT), 1.2f))
                    g.DrawPath(borderPen, cardPath);
            }

            // Left glowing cyan Antigravity "A" emblem
            RectangleF orb = new RectangleF(card.X + 16f, card.Y + (card.Height - 44f) / 2f, 44f, 44f);
            using (var glowBrush = new SolidBrush(Color.FromArgb((int)(55 + hoverT * 35), 56, 189, 248)))
                g.FillEllipse(glowBrush, orb.X - 4f, orb.Y - 4f, orb.Width + 8f, orb.Height + 8f);
            using (var orbBrush = new LinearGradientBrush(orb, Color.FromArgb(56, 189, 248), Color.FromArgb(37, 99, 235), 45f))
                g.FillEllipse(orbBrush, orb);
            using (var orbPen = new Pen(Color.FromArgb(175, 224, 242, 254), 1.3f))
                g.DrawEllipse(orbPen, orb);
            using (var ringPen = new Pen(Color.FromArgb(140, 224, 242, 254), 1.2f))
            {
                var st = g.Save();
                g.TranslateTransform(orb.X + orb.Width / 2f, orb.Y + orb.Height / 2f);
                g.RotateTransform(-22f);
                g.DrawEllipse(ringPen, -19.5f, -6.5f, 39f, 13f);
                g.Restore(st);
            }
            using (var af = new Font("Segoe UI", 15f, FontStyle.Bold))
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("A", af, Brushes.White, new RectangleF(orb.X, orb.Y + 0.5f, orb.Width, orb.Height), sfCenter);

            // Right frosted white full-pill CTA button + "Sponsor this space" mini-link
            float btnW = 158f, btnH = 32f;
            float btnX = card.Right - btnW - 20f;
            float btnY = card.Y + 11f;
            RectangleF ctaRect = new RectangleF(btnX, btnY, btnW, btnH);
            using (GraphicsPath ctaPath = UiTheme.RoundedRect(ctaRect, btnH / 2f))
            {
                Color c1 = (hover && !hoverSponsor) ? Color.White : Color.FromArgb(241, 248, 255);
                Color c2 = (hover && !hoverSponsor) ? Color.FromArgb(224, 242, 254) : Color.FromArgb(226, 238, 252);
                using (var ctaBrush = new LinearGradientBrush(ctaRect, c1, c2, 90f))
                    g.FillPath(ctaBrush, ctaPath);
                using (var ctaBorder = new Pen(Color.White, 1.1f))
                    g.DrawPath(ctaBorder, ctaPath);
            }
            using (var cf = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
            using (var cfb = new SolidBrush(Color.FromArgb(15, 23, 42)))
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("Try Antigravity  \u2192", cf, cfb, ctaRect, sfCenter);

            using (var mf = new Font("Segoe UI", 7.8f, hoverSponsor ? FontStyle.Underline : FontStyle.Regular))
            using (var mb = new SolidBrush(hoverSponsor ? Color.White : Color.FromArgb(219, 234, 254)))
            {
                string stext = "Sponsor this space";
                SizeF ssz = g.MeasureString(stext, mf);
                float sx = ctaRect.X + (ctaRect.Width - ssz.Width) / 2f;
                sponsorHitRect = new RectangleF(sx - 2f, ctaRect.Bottom + 4f, ssz.Width + 4f, ssz.Height + 2f);
                g.DrawString(stext, mf, mb, sx, sponsorHitRect.Y);
            }

            // Center text area: frosted pill badge + headline + subtitle
            float textX = orb.Right + 16f;
            float textMaxW = Math.Max(120f, ctaRect.Left - textX - 18f);

            using (var pf = new Font("Segoe UI", 6.8f, FontStyle.Bold))
            {
                string pill = "FEATURED SPONSOR";
                SizeF psz = g.MeasureString(pill, pf);
                RectangleF pillRc = new RectangleF(textX, card.Y + 9f, psz.Width + 14f, 17f);
                using (GraphicsPath pp = UiTheme.RoundedRect(pillRc, 8.5f))
                using (var pb = new SolidBrush(Color.FromArgb(55, 147, 197, 253)))
                using (var ppen = new Pen(Color.FromArgb(115, 191, 219, 254), 1f))
                {
                    g.FillPath(pb, pp);
                    g.DrawPath(ppen, pp);
                }
                using (var ptb = new SolidBrush(Color.FromArgb(224, 242, 254)))
                    g.DrawString(pill, pf, ptb, pillRc.X + 7f, pillRc.Y + 2f);
            }

            using (var hf = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (var sfEllipsis = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString("Google Antigravity \u2014 The Agentic AI IDE", hf, Brushes.White,
                    new RectangleF(textX, card.Y + 28f, textMaxW, 22f), sfEllipsis);
            }

            using (var subf = new Font("Segoe UI", 8.4f))
            using (var subb = new SolidBrush(Color.FromArgb(219, 234, 254)))
            using (var sfEllipsis = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString("Build, deploy & ship faster with next-gen autonomous multi-agent AI workflows  \u2022  antigravity.google",
                    subf, subb, new RectangleF(textX, card.Y + 50f, textMaxW, 18f), sfEllipsis);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Mutex appMutex = null;
            bool created;
            try { appMutex = new Mutex(false, @"Global\OldWinCleaner_AppMutex", out created); }
            catch
            {
                try { appMutex = new Mutex(false, @"Local\OldWinCleaner_AppMutex", out created); }
                catch { appMutex = null; }
            }
            try { Application.Run(new MainForm()); }
            finally { if (appMutex != null) appMutex.Dispose(); }
        }
    }
}




