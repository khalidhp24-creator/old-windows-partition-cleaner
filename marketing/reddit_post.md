# Reddit Post Kit: Old Windows Partition Cleaner

> Read each subreddit's self-promotion rules first. Many require 9:1 participation, a flair, or mod approval. Post as yourself and disclose you are the developer.
> Suggested subreddits: r/software, r/windows, r/Windows11, r/sysadmin (Free Tool Friday if allowed), r/DataHoarder, r/pcmasterrace (check rules), r/csharp (dev angle), r/opensource.

---

## Option A: General (r/software, r/windows, r/Windows11)

**Title:**
I built a free tool to wipe an OLD Windows install from a second drive while keeping your personal files (Desktop, Documents, Pictures, OneDrive)

**Body:**

After a drive upgrade I was left with a D: partition holding my old Windows install: `Windows`, `Program Files`, `ProgramData`, and a huge `Users\<me>\AppData` (hundreds of thousands of `.gradle` and cache files). Formatting meant losing the stuff I wanted to keep, and Explorer deleting took forever or died on "access denied" and 260-char path errors.

So I wrote **Old Windows Partition Cleaner**, a small free Windows tool that:

- Deletes `Windows`, `Program Files`, `ProgramData`, `Windows.old`, `pagefile.sys`/`hiberfil.sys` and profile junk from an **inactive** Windows partition
- **Keeps** `Desktop`, `Documents`, `Pictures`, `Downloads`, `Music`, `Videos`, `Contacts`, `Saved Games`, `CrossDevice`, `OneDrive*`, `Dropbox*`, `Google Drive*`, `iCloud*`
- Refuses to touch your running `C:` drive (and the drive the app runs from)
- Does not follow NTFS junctions/symlinks, so old `C:\Users\...` links can't drag it into your live system
- Requires a **dry-run scan first**, then you type `DELETE D` to confirm
- Has extra tabs: remove empty / `.ini`-only folders, a Desktop collector, and optional `CHKDSK /F` afterwards
- Writes logs: full log, a "slow items (5s+)" log, and grouped unique error causes

**Real test on my own drive:** 1,002,586 files and 169,917 folders (113.27 GB) removed in 7m 56s. It uses native Win32 long-path APIs plus backup/restore/take-ownership privileges instead of slow recursive `icacls`, which is what took 30+ minutes in my first attempt.

It's free and open source (MIT), no installer bloat, no telemetry in the app. There is one small sponsor banner at the bottom (a static image, no tracking SDK) that helps me justify the time.

- Website / download: https://oldwincleaner-ads.vercel.app/
- Source: https://github.com/khalidhp24-creator/old-windows-partition-cleaner

**Please read:** deletion is permanent. Run the dry-run, check the "will be deleted / kept" lists, and keep a backup of anything you care about. Feedback, bug reports and feature ideas are very welcome. I'm the developer and happy to answer questions.

---

## Option B: Technical (r/sysadmin, r/csharp, r/DataHoarder)

**Title:**
Deleting 1M files / 113 GB from an old Windows partition in 8 minutes: why icacls /T was the bottleneck (and the native Win32 approach I used instead)

**Body:**

I had an old Windows install on a secondary NTFS volume and the usual approach (`takeown` + `icacls /T` + `rd /s`) ran for 30+ minutes on `.gradle` and `WinSxS` alone.

What made the difference in a small C# WinForms tool (.NET Framework, no external deps):

1. **No per-tree ACL crawl.** Enable `SeBackupPrivilege`, `SeRestorePrivilege`, `SeTakeOwnershipPrivilege` on the process token. Only when a single item still fails, take ownership/unlock that one item with `SetNamedSecurityInfoW`.
2. **`\\?\` long paths** everywhere, so 260-char limits stop mattering.
3. **`SetFileInformationByHandle` with `FileDispositionInfoEx`** (POSIX delete + ignore readonly), falling back to `FileDispositionInfo`.
4. **Reparse points are never followed.** Old `C:\Users` junctions would otherwise walk into the live system. Cloud Files placeholders (OneDrive / CrossDevice, tag `0x9000x01A`) are handled by clearing the reparse tag with `FSCTL_DELETE_REPARSE_POINT` where needed. I was bitten by `GetFileAttributesW` clobbering `LastError` and reporting "Win32 error 0" for those.
5. **Safety:** blocks the live system drive and its own drive, mandatory dry-run, typed confirmation.
6. It also logs anything taking >= 5 s, plus a grouped unique-error summary.

Result: 1,002,586 files / 169,917 dirs / 113.27 GB in 07:56.

Free, MIT, source here: https://github.com/khalidhp24-creator/old-windows-partition-cleaner
Downloads: https://oldwincleaner-ads.vercel.app/

Happy to take criticism on the delete strategy, especially edge cases I haven't hit (dedup'd volumes, ReFS, BitLocker-locked drives).

---

## Tips
- Use the **Square** banner (`marketing/banners/banner_square_1080x1080.png`) as the image post, or the **Social** banner for link posts.
- Post when US/EU daytime overlaps (weekdays ~14:00-17:00 UTC).
- Reply to every comment in the first 2 hours; be honest about the sponsor banner (it builds trust).
- Do not cross-post the same text to many subs at once; stagger by a few days and adapt.
- Each QR carries `?src=...` so you can see which banner brings traffic in Vercel logs.
