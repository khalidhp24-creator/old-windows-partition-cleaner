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
[assembly: AssemblyVersion("1.4.1.0")]
[assembly: AssemblyInformationalVersion("1.4.1")]
[assembly: AssemblyFileVersion("1.4.1.0")]

namespace DeleteWin
{
    static class AppInfo
    {
        public const string Version = "1.4.1";
        public const string FileVer = "1.4.1.0";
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

    // ---------------------------------------------------------------- UI
    class MainForm : Form
    {
        Label lblTimer;
        System.Windows.Forms.Timer clock;
        DateTime deleteStart;
        string currentLogPath;
        ComboBox cboDrive;
        Label lblWarn, lblStatus;
        TabControl tabs;
        ListBox lstDelete, lstKeep, lstEmpty, lstDeskCollect, lstDeskSkip;
        Button btnRefresh, btnScan, btnDelete, btnCancel, btnChkdskNow;
        CheckBox chkAutoChkdsk;
        TextBox txtEmptyPath, txtDesktopPath;
        Label lblDeskDest;
        Button btnBrowseFolder, btnUseDrive, btnEmptyScan, btnEmptyDelete, btnEmptyCancel;
        Button btnDeskBrowse, btnMyDesktop, btnDeskScan, btnDeskCollect, btnDeskOpenLast;
        CheckBox chkRemoveRoot;
        ProgressBar bar;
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
            Text = AppInfo.Title;
            Font = new Font("Segoe UI", 9f);
            Size = new Size(1000, 848);
            MinimumSize = new Size(940, 680);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8) };
            top.Controls.Add(new Label { Text = "Target drive:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            cboDrive = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList };
            cboDrive.SelectedIndexChanged += delegate
            {
                scanned = false; btnDelete.Enabled = false; Preview();
                var di = cboDrive.SelectedItem as DriveItem;
                if (di != null && txtEmptyPath != null && string.IsNullOrWhiteSpace(txtEmptyPath.Text))
                    txtEmptyPath.Text = di.Root;
            };
            top.Controls.Add(cboDrive);
            btnRefresh = new Button { Text = "Refresh", AutoSize = true };
            btnRefresh.Click += delegate { LoadDrives(); };
            top.Controls.Add(btnRefresh);
            chkAutoChkdsk = new CheckBox
            {
                Text = "CHKDSK /F after delete/remove", Checked = true, AutoSize = true,
                Margin = new Padding(10, 6, 4, 0)
            };
            top.Controls.Add(chkAutoChkdsk);
            btnChkdskNow = new Button { Text = "CHKDSK /F Now", AutoSize = true };
            btnChkdskNow.Click += delegate { StartChkdskOnly(); };
            top.Controls.Add(btnChkdskNow);
            var topWrap = new Panel { Dock = DockStyle.Top, Height = 40 };
            lblTimer = new Label
            {
                Dock = DockStyle.Right, Width = 170, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Consolas", 16f, FontStyle.Bold), ForeColor = Color.DimGray, Text = "00:00:00"
            };
            top.Dock = DockStyle.Fill;
            topWrap.Controls.Add(top);
            topWrap.Controls.Add(lblTimer);
            clock = new System.Windows.Forms.Timer { Interval = 500 };
            clock.Tick += delegate { lblTimer.Text = (DateTime.Now - deleteStart).ToString(@"hh\:mm\:ss"); };

            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            lblWarn = new Label
            {
                Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(253, 231, 233), ForeColor = Color.FromArgb(164, 38, 44),
                Padding = new Padding(8, 0, 0, 0),
                Text = "WARNING: The running system drive " + sys.TrimEnd('\\') +
                       " is protected and cannot be selected. Deletion is PERMANENT."
            };

            tabs = new TabControl { Dock = DockStyle.Top, Height = 320 };

            // ---- Tab 1: Old Windows Partition Cleaner
            var tabPartition = new TabPage("1. Old Windows Partition Cleaner");
            var lists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(6) };
            lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            var gDel = new GroupBox { Text = "Will be DELETED", Dock = DockStyle.Fill };
            lstDelete = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
            gDel.Controls.Add(lstDelete);
            var gKeep = new GroupBox { Text = "Will be KEPT (per user profile)", Dock = DockStyle.Fill };
            lstKeep = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
            gKeep.Controls.Add(lstKeep);
            lists.Controls.Add(gDel, 0, 0);
            lists.Controls.Add(gKeep, 1, 0);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8, 6, 8, 0) };
            btnScan = new Button { Text = "Scan (Dry Run)", Width = 130, Height = 30 };
            btnScan.Click += delegate { Start(true); };
            btnDelete = new Button
            {
                Text = "Delete...", Width = 130, Height = 30, Enabled = false,
                BackColor = Color.FromArgb(196, 43, 28), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
            };
            btnDelete.Click += delegate { Start(false); };
            btnCancel = new Button { Text = "Cancel", Width = 100, Height = 30, Enabled = false };
            btnCancel.Click += delegate { if (engine != null) engine.Cancel = true; };
            buttons.Controls.AddRange(new Control[] { btnScan, btnDelete, btnCancel });
            tabPartition.Controls.Add(lists);
            tabPartition.Controls.Add(buttons);

            // ---- Tab 2: Empty & .INI-Only Folder Cleaner
            var tabEmpty = new TabPage("2. Empty & .INI-Only Folder Cleaner");
            var emptyTop = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(6, 5, 6, 0) };
            emptyTop.Controls.Add(new Label { Text = "Drive or folder:", AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            txtEmptyPath = new TextBox { Width = 340 };
            txtEmptyPath.TextChanged += delegate { emptyScanned = false; btnEmptyDelete.Enabled = false; };
            emptyTop.Controls.Add(txtEmptyPath);
            btnBrowseFolder = new Button { Text = "Browse...", AutoSize = true };
            btnBrowseFolder.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select a drive or folder tree to scan for empty and .ini-only folders";
                    if (Directory.Exists(txtEmptyPath.Text)) dlg.SelectedPath = txtEmptyPath.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtEmptyPath.Text = dlg.SelectedPath;
                }
            };
            emptyTop.Controls.Add(btnBrowseFolder);
            btnUseDrive = new Button { Text = "Use Target Drive", AutoSize = true };
            btnUseDrive.Click += delegate
            {
                var di = cboDrive.SelectedItem as DriveItem;
                if (di != null) txtEmptyPath.Text = di.Root;
            };
            emptyTop.Controls.Add(btnUseDrive);
            chkRemoveRoot = new CheckBox { Text = "Remove target folder too if empty", AutoSize = true, Margin = new Padding(8, 4, 0, 0) };
            chkRemoveRoot.CheckedChanged += delegate { emptyScanned = false; btnEmptyDelete.Enabled = false; };
            emptyTop.Controls.Add(chkRemoveRoot);

            var gEmpty = new GroupBox { Text = "Empty & .INI-Only Folders to Remove (run Dry-Run Scan first)", Dock = DockStyle.Fill, Padding = new Padding(6) };
            lstEmpty = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, Font = new Font("Consolas", 9f) };
            gEmpty.Controls.Add(lstEmpty);

            var emptyButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8, 6, 8, 0) };
            btnEmptyScan = new Button { Text = "Scan Empty / .INI (Dry Run)", Width = 190, Height = 30 };
            btnEmptyScan.Click += delegate { StartEmpty(true); };
            btnEmptyDelete = new Button
            {
                Text = "Remove Empty / .INI...", Width = 180, Height = 30, Enabled = false,
                BackColor = Color.FromArgb(196, 43, 28), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
            };
            btnEmptyDelete.Click += delegate { StartEmpty(false); };
            btnEmptyCancel = new Button { Text = "Cancel", Width = 100, Height = 30, Enabled = false };
            btnEmptyCancel.Click += delegate { if (engine != null) engine.Cancel = true; };
            emptyButtons.Controls.AddRange(new Control[] { btnEmptyScan, btnEmptyDelete, btnEmptyCancel });

            tabEmpty.Controls.Add(gEmpty);
            tabEmpty.Controls.Add(emptyButtons);
            tabEmpty.Controls.Add(emptyTop);

            // ---- Tab 3: Desktop Collector
            var tabDesktop = new TabPage("3. Desktop Collector");
            var deskTop = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(6, 5, 6, 0) };
            deskTop.Controls.Add(new Label { Text = "Desktop folder:", AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            txtDesktopPath = new TextBox
            {
                Width = 300,
                Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };
            txtDesktopPath.TextChanged += delegate { PreviewDesktop(false); };
            deskTop.Controls.Add(txtDesktopPath);
            btnDeskBrowse = new Button { Text = "Browse...", AutoSize = true };
            btnDeskBrowse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select the Windows Desktop folder to organize";
                    if (Directory.Exists(txtDesktopPath.Text)) dlg.SelectedPath = txtDesktopPath.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtDesktopPath.Text = dlg.SelectedPath;
                }
            };
            deskTop.Controls.Add(btnDeskBrowse);
            btnMyDesktop = new Button { Text = "My Desktop", AutoSize = true };
            btnMyDesktop.Click += delegate
            {
                txtDesktopPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                PreviewDesktop(true);
            };
            deskTop.Controls.Add(btnMyDesktop);
            lblDeskDest = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 90, 158),
                Margin = new Padding(10, 6, 0, 0),
                Text = "New folder: " + Rules.DesktopCollectionPrefix + DateTime.Now.ToString("yyyy-MM-dd")
            };
            deskTop.Controls.Add(lblDeskDest);

            var deskLists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(6) };
            deskLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            deskLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            var gDeskCol = new GroupBox { Text = "Will be COLLECTED (Files moved; Folders ask confirmation)", Dock = DockStyle.Fill };
            lstDeskCollect = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, Font = new Font("Consolas", 9f) };
            gDeskCol.Controls.Add(lstDeskCollect);
            var gDeskSkip = new GroupBox { Text = "Will be SKIPPED (Shortcuts & Past Collections)", Dock = DockStyle.Fill };
            lstDeskSkip = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, Font = new Font("Consolas", 9f) };
            gDeskSkip.Controls.Add(lstDeskSkip);
            deskLists.Controls.Add(gDeskCol, 0, 0);
            deskLists.Controls.Add(gDeskSkip, 1, 0);

            var deskButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8, 6, 8, 0) };
            btnDeskScan = new Button { Text = "Scan Desktop", Width = 130, Height = 30 };
            btnDeskScan.Click += delegate { PreviewDesktop(true); };
            btnDeskCollect = new Button
            {
                Text = "Collect to Dated Folder...", Width = 190, Height = 30, Enabled = false,
                BackColor = Color.FromArgb(0, 103, 192), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
            };
            btnDeskCollect.Click += delegate { StartDesktopCollect(); };
            btnDeskOpenLast = new Button { Text = "Open Collected Folder", Width = 170, Height = 30, Enabled = false };
            btnDeskOpenLast.Click += delegate
            {
                if (!string.IsNullOrEmpty(lastCollectedFolder) && Directory.Exists(lastCollectedFolder))
                    try { Process.Start("explorer.exe", "\"" + lastCollectedFolder + "\""); } catch { }
            };
            deskButtons.Controls.AddRange(new Control[] { btnDeskScan, btnDeskCollect, btnDeskOpenLast });

            tabDesktop.Controls.Add(deskLists);
            tabDesktop.Controls.Add(deskButtons);
            tabDesktop.Controls.Add(deskTop);

            // ---- Tab 4: About
            var tabAbout = new TabPage("4. About");
            var aboutWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16), BackColor = SystemColors.Window };

            var picIcon = new PictureBox
            {
                Location = new Point(16, 16), Size = new Size(64, 64),
                SizeMode = PictureBoxSizeMode.Zoom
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

            var aboutRight = new Panel { Location = new Point(96, 12), Size = new Size(840, 260), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };

            var titleRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            titleRow.Controls.Add(new Label
            {
                Text = "Khalid's Old Windows Partition Cleaner", AutoSize = true,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 2, 10, 0)
            });
            titleRow.Controls.Add(new Label
            {
                Text = "STABLE RELEASE  |  v" + AppInfo.Version, AutoSize = true,
                BackColor = Color.FromArgb(220, 252, 231), ForeColor = Color.FromArgb(22, 101, 52),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Padding = new Padding(7, 4, 7, 4), Margin = new Padding(0, 4, 0, 0)
            });

            var lblAboutDesc = new Label
            {
                Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 4, 0, 0),
                ForeColor = Color.FromArgb(64, 64, 64),
                Text = "Safely removes Windows, Program Files, ProgramData, system leftovers, and profile caches from an inactive Windows partition while protecting your live system drive and personal/synced folders (Desktop, Documents, Pictures, Downloads, Music, Videos, Contacts, Saved Games, CrossDevice, OneDrive, and cloud sync roots)."
            };

            var metaPanel = new TableLayoutPanel { Dock = DockStyle.Top, Height = 82, ColumnCount = 2, RowCount = 3, Padding = new Padding(0, 6, 0, 0) };
            metaPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
            metaPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            metaPanel.Controls.Add(new Label { Text = "Developer / Publisher:", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 0) }, 0, 0);
            metaPanel.Controls.Add(new Label { Text = AppInfo.Author, AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 3, 0, 0) }, 1, 0);

            metaPanel.Controls.Add(new Label { Text = "Contact / Support:", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 5, 0, 0) }, 0, 1);
            var contactRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            var lnkContact = new LinkLabel { Text = AppInfo.Contact, AutoSize = true, Margin = new Padding(0, 4, 10, 0) };
            lnkContact.LinkClicked += delegate
            {
                try { Process.Start("mailto:" + AppInfo.Contact); }
                catch
                {
                    try { Clipboard.SetText(AppInfo.Contact); } catch { }
                    MessageBox.Show(this, "Contact email copied to clipboard:\r\n" + AppInfo.Contact, "Contact", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            var btnCopyEmail = new Button { Text = "Copy Email", AutoSize = true, Height = 23, Margin = new Padding(0, 1, 0, 0) };
            btnCopyEmail.Click += delegate
            {
                try { Clipboard.SetText(AppInfo.Contact); lblStatus.Text = "Copied contact email: " + AppInfo.Contact; }
                catch { }
            };
            contactRow.Controls.Add(lnkContact);
            contactRow.Controls.Add(btnCopyEmail);
            metaPanel.Controls.Add(contactRow, 1, 1);

            metaPanel.Controls.Add(new Label { Text = "Release Info:", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 0) }, 0, 2);
            metaPanel.Controls.Add(new Label
            {
                Text = AppInfo.Copyright + "   |   File Version: " + AppInfo.FileVer + "   |   Channel: " + AppInfo.Channel,
                AutoSize = true, ForeColor = Color.FromArgb(64, 64, 64), Margin = new Padding(0, 4, 0, 0)
            }, 1, 2);

            var aboutBtns = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 6, 0, 0) };
            var btnOpenLogs = new Button { Text = "Open Logs Folder", Width = 140, Height = 28 };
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
            var btnOpenAppDir = new Button { Text = "Open App Folder", Width = 140, Height = 28 };
            btnOpenAppDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Application.ExecutablePath) + "\""); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Open App Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            aboutBtns.Controls.Add(btnOpenLogs);
            aboutBtns.Controls.Add(btnOpenAppDir);
            var btnGitHub = new Button { Text = "GitHub Project", Width = 140, Height = 28 };
            btnGitHub.Click += delegate
            {
                try { Process.Start(AppInfo.ProjectUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "GitHub Project", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            aboutBtns.Controls.Add(btnGitHub);
            var btnWebsite = new Button { Text = "Project Website", Width = 140, Height = 28 };
            btnWebsite.Click += delegate
            {
                try { Process.Start(AppInfo.WebsiteUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Project Website", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            aboutBtns.Controls.Add(btnWebsite);
            var btnSponsorAbout = new Button { Text = "Sponsor / Partner", Width = 140, Height = 28 };
            btnSponsorAbout.Click += delegate
            {
                try { Process.Start(AppInfo.SponsorUrl); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Sponsor / Partner", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            aboutBtns.Controls.Add(btnSponsorAbout);

            aboutRight.Controls.Add(aboutBtns);
            aboutRight.Controls.Add(metaPanel);
            aboutRight.Controls.Add(lblAboutDesc);
            aboutRight.Controls.Add(titleRow);

            aboutWrap.Controls.Add(picIcon);
            aboutWrap.Controls.Add(aboutRight);
            tabAbout.Controls.Add(aboutWrap);

            tabs.TabPages.Add(tabPartition);
            tabs.TabPages.Add(tabEmpty);
            tabs.TabPages.Add(tabDesktop);
            tabs.TabPages.Add(tabAbout);

            bar = new ProgressBar { Dock = DockStyle.Top, Height = 18, Style = ProgressBarStyle.Blocks };
            lblStatus = new Label { Dock = DockStyle.Top, Height = 24, Padding = new Padding(8, 4, 0, 0), Text = "Select a drive, then run a dry-run scan." };
            txtLog = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                ReadOnly = true, Font = new Font("Consolas", 9f), BackColor = Color.FromArgb(30, 30, 30),
                ForeColor = Color.Gainsboro
            };

            var banner = new SponsorBanner();

            Controls.Add(txtLog);
            Controls.Add(banner);
            Controls.Add(lblStatus);
            Controls.Add(bar);
            Controls.Add(tabs);
            Controls.Add(lblWarn);
            Controls.Add(topWrap);

            LoadDrives();
            PreviewDesktop(false);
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
                    "Personal & synced folders (Desktop, Documents, Pictures, CrossDevice, OneDrive, ...) are kept.\r\n\r\n" +
                    "Type  " + expected + "  to continue:");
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
                lblTimer.ForeColor = Color.FromArgb(196, 43, 28);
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
            bar.Value = 0;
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
                lblTimer.ForeColor = Color.ForestGreen;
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
            lblTimer.ForeColor = Color.FromArgb(196, 43, 28);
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
                    bar.Value = 0;
                    SetBusy(false);
                    clock.Stop();
                    TimeSpan total = DateTime.Now - deleteStart;
                    lblTimer.Text = total.ToString(@"hh\:mm\:ss");
                    lblTimer.ForeColor = Color.ForestGreen;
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
                lblTimer.ForeColor = Color.FromArgb(196, 43, 28);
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
            bar.Value = 0;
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
                lblTimer.ForeColor = Color.ForestGreen;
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
                f.Text = "Confirm Folder Move (" + index + " of " + total + ")";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.ClientSize = new Size(540, 175);
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.Font = Font;

                string name = Path.GetFileName(folderPath);
                var lbl = new Label
                {
                    Left = 14, Top = 14, Width = 512, Height = 104,
                    Text = "Move this Desktop folder into  " + destFolderName + " ?\r\n\r\n" +
                           "Folder: " + name + "\r\n" +
                           "Path:   " + folderPath
                };
                var bMove = new Button { Text = "Move Folder", Left = 14, Top = 130, Width = 96, Height = 30 };
                var bMoveAll = new Button { Text = "Move All", Left = 116, Top = 130, Width = 86, Height = 30 };
                var bSkip = new Button { Text = "Skip Folder", Left = 208, Top = 130, Width = 94, Height = 30 };
                var bSkipAll = new Button { Text = "Skip All", Left = 308, Top = 130, Width = 86, Height = 30 };
                var bCancel = new Button { Text = "Cancel", Left = 430, Top = 130, Width = 96, Height = 30, DialogResult = DialogResult.Cancel };

                FolderChoice choice = FolderChoice.Cancel;
                bMove.Click += delegate { choice = FolderChoice.MoveOne; f.DialogResult = DialogResult.OK; };
                bMoveAll.Click += delegate { choice = FolderChoice.MoveAll; f.DialogResult = DialogResult.OK; };
                bSkip.Click += delegate { choice = FolderChoice.SkipOne; f.DialogResult = DialogResult.OK; };
                bSkipAll.Click += delegate { choice = FolderChoice.SkipAll; f.DialogResult = DialogResult.OK; };

                f.Controls.AddRange(new Control[] { lbl, bMove, bMoveAll, bSkip, bSkipAll, bCancel });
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
            lblTimer.ForeColor = Color.FromArgb(196, 43, 28);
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
            bar.Value = 0;
            SetBusy(false);
            clock.Stop();
            TimeSpan total = DateTime.Now - deleteStart;
            lblTimer.Text = total.ToString(@"hh\:mm\:ss");
            lblTimer.ForeColor = Color.ForestGreen;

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

        string Prompt(string title, string text)
        {
            using (var f = new Form())
            {
                f.Text = title; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.StartPosition = FormStartPosition.CenterParent;
                f.ClientSize = new Size(440, 170); f.MaximizeBox = false; f.MinimizeBox = false; f.Font = Font;
                var l = new Label { Text = text, Left = 12, Top = 12, Width = 416, Height = 80 };
                var t = new TextBox { Left = 12, Top = 96, Width = 416 };
                var ok = new Button { Text = "Delete", Left = 262, Top = 130, Width = 80, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 348, Top = 130, Width = 80, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, t, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }
    }

    // ---------------------------------------------------------------- Sponsor Banner
    class SponsorBanner : Control
    {
        bool hover;
        bool hoverSponsor;
        RectangleF sponsorHitRect = RectangleF.Empty;

        public SponsorBanner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Bottom;
            Height = 68;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Invalidate();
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
            Invalidate();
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

            Rectangle rc = ClientRectangle;
            if (rc.Width <= 0 || rc.Height <= 0) return;

            // Cosmic dark-navy to deep-violet full-width background
            using (var bg = new LinearGradientBrush(rc, Color.FromArgb(11, 16, 32), Color.FromArgb(31, 23, 66), 12f))
            {
                var blend = new ColorBlend(3);
                blend.Colors = new[] { Color.FromArgb(11, 16, 32), Color.FromArgb(20, 30, 60), Color.FromArgb(31, 23, 66) };
                blend.Positions = new[] { 0f, 0.55f, 1f };
                bg.InterpolationColors = blend;
                g.FillRectangle(bg, rc);
            }

            // Subtle decorative orbital arcs
            using (var arcPen = new Pen(Color.FromArgb(30, 56, 189, 248), 1.2f))
            {
                g.DrawArc(arcPen, -20, -28, 170, 120, -20, 140);
                g.DrawArc(arcPen, rc.Width - 260, -40, 300, 145, 110, 145);
            }

            // Top glowing hairline
            using (var topPen = new Pen(hover ? Color.FromArgb(99, 102, 241) : Color.FromArgb(79, 70, 229), 2f))
                g.DrawLine(topPen, 0, 1, rc.Width, 1);

            // Left circular glowing orbital "A" emblem
            RectangleF orb = new RectangleF(16f, 13f, 42f, 42f);
            using (var glowBrush = new SolidBrush(Color.FromArgb(hover ? 75 : 48, 56, 189, 248)))
                g.FillEllipse(glowBrush, orb.X - 4f, orb.Y - 4f, orb.Width + 8f, orb.Height + 8f);
            using (var orbBrush = new LinearGradientBrush(orb, Color.FromArgb(56, 189, 248), Color.FromArgb(79, 70, 229), 45f))
                g.FillEllipse(orbBrush, orb);
            using (var orbPen = new Pen(Color.FromArgb(140, 186, 230, 253), 1.3f))
                g.DrawEllipse(orbPen, orb);
            using (var ringPen = new Pen(Color.FromArgb(115, 224, 242, 254), 1.2f))
            {
                var st = g.Save();
                g.TranslateTransform(orb.X + orb.Width / 2f, orb.Y + orb.Height / 2f);
                g.RotateTransform(-22f);
                g.DrawEllipse(ringPen, -19f, -6.5f, 38f, 13f);
                g.Restore(st);
            }
            using (var af = new Font("Segoe UI", 15f, FontStyle.Bold))
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("A", af, Brushes.White, new RectangleF(orb.X, orb.Y + 0.5f, orb.Width, orb.Height), sfCenter);

            // Right CTA button + "Sponsor this space" mini-link
            float btnW = 154f, btnH = 30f;
            float btnX = rc.Width - btnW - 18f;
            float btnY = 10f;
            RectangleF ctaRect = new RectangleF(btnX, btnY, btnW, btnH);
            using (GraphicsPath ctaPath = RoundedRect(ctaRect, 7f))
            {
                Color c1 = hover && !hoverSponsor ? Color.FromArgb(99, 102, 241) : Color.FromArgb(79, 70, 229);
                Color c2 = hover && !hoverSponsor ? Color.FromArgb(56, 189, 248) : Color.FromArgb(14, 165, 233);
                using (var ctaBrush = new LinearGradientBrush(ctaRect, c1, c2, 0f))
                    g.FillPath(ctaBrush, ctaPath);
                using (var ctaBorder = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                    g.DrawPath(ctaBorder, ctaPath);
            }
            using (var cf = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("Try Antigravity  \u2192", cf, Brushes.White, ctaRect, sfCenter);

            using (var mf = new Font("Segoe UI", 7.8f, FontStyle.Underline))
            using (var mb = new SolidBrush(hoverSponsor ? Color.FromArgb(186, 230, 253) : Color.FromArgb(148, 163, 184)))
            {
                string stext = "Sponsor this space";
                SizeF ssz = g.MeasureString(stext, mf);
                sponsorHitRect = new RectangleF(ctaRect.Right - ssz.Width - 2f, ctaRect.Bottom + 4f, ssz.Width + 4f, ssz.Height + 2f);
                g.DrawString(stext, mf, mb, sponsorHitRect.X + 2f, sponsorHitRect.Y);
            }

            // Center text area: pill badge + headline + subtitle
            float textX = orb.Right + 14f;
            float textMaxW = Math.Max(120f, ctaRect.Left - textX - 16f);

            using (var pf = new Font("Segoe UI", 7f, FontStyle.Bold))
            {
                string pill = "FEATURED SPONSOR";
                SizeF psz = g.MeasureString(pill, pf);
                RectangleF pillRc = new RectangleF(textX, 11f, psz.Width + 12f, 17f);
                using (GraphicsPath pp = RoundedRect(pillRc, 8f))
                using (var pb = new SolidBrush(Color.FromArgb(58, 99, 102, 241)))
                using (var ppen = new Pen(Color.FromArgb(110, 165, 180, 252), 1f))
                {
                    g.FillPath(pb, pp);
                    g.DrawPath(ppen, pp);
                }
                using (var ptb = new SolidBrush(Color.FromArgb(199, 210, 254)))
                    g.DrawString(pill, pf, ptb, pillRc.X + 6f, pillRc.Y + 2f);

                using (var hf = new Font("Segoe UI", 10.5f, FontStyle.Bold))
                using (var sfEllipsis = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    float headX = pillRc.Right + 10f;
                    float headW = Math.Max(40f, ctaRect.Left - headX - 14f);
                    g.DrawString("Google Antigravity \u2014 The Agentic AI IDE", hf, Brushes.White,
                        new RectangleF(headX, 9f, headW, 22f), sfEllipsis);
                }
            }

            using (var subf = new Font("Segoe UI", 8.5f))
            using (var subb = new SolidBrush(Color.FromArgb(203, 213, 225)))
            using (var sfEllipsis = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString("Build, plan & ship faster with autonomous multi-agent coding workflows  \u2022  antigravity.google",
                    subf, subb, new RectangleF(textX, 36f, textMaxW, 20f), sfEllipsis);
            }
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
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




