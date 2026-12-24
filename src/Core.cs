using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TidyUp
{
    public enum Category { Junk, Leftover, Unused }
    public enum Level { Safe, Likely, Check }
    public enum Mode { ClearContents, RecycleFolder, RecycleFile, EmptyBin }

    public class Note
    {
        public string Key; public object[] Args;
        public Note(string key, params object[] args) { Key = key; Args = args; }
        public override string ToString() { return L.F(Key, Args); }
    }

    public class Item : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public Category Cat;
        public Mode Mode;
        public string Path = "";
        public string TitleKey;           // localized title (junk rows)
        public string Name = "";          // literal title (files and folders)
        public List<Note> Notes = new List<Note>();
        public DateTime? LastUsed { get; set; }
        public long Size { get; set; }
        public Level Level { get; set; }
        public bool NeedsAdmin;
        public int MinAgeDays;
        public string[] BlockedBy = new string[0];

        bool selected;
        public bool Selected
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Raise("Selected"); } }
        }
        public string Title { get { return TitleKey != null ? L.T(TitleKey) : Name; } }
        public string PathText { get { return Path; } }
        public string SizeText { get { return Fmt.Size(Size); } }
        public string LastText { get { return LastUsed.HasValue ? Fmt.Age(LastUsed.Value) : "–"; } }
        public string LevelText { get { return L.T("level." + Level); } }
        public string LevelName { get { return Level.ToString(); } }
        public string NoteText
        {
            get
            {
                var parts = Notes.Select(n => n.ToString()).ToList();
                if (NeedsAdmin && !Sys.IsAdmin) parts.Add(L.T("note.admin"));
                return string.Join("\n", parts);
            }
        }
        public void Refresh() { Raise(""); }
        void Raise(string p)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(p));
        }
    }

    public static class Fmt
    {
        public static string Size(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 || v >= 100 ? "0" : "0.0") + " " + u[i];
        }
        public static string Age(DateTime t)
        {
            int d = Math.Max(0, (int)(DateTime.Now - t).TotalDays);
            if (d < 1) return L.T("age.today");
            if (d < 60) return L.F("age.days", d);
            if (d < 730) return L.F("age.months", d / 30);
            return L.F("age.years", d / 365);
        }
    }

    public static class Sys
    {
        public static readonly bool IsAdmin =
            new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        public static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        public static string Long(string p) { return p.StartsWith(@"\\") ? p : @"\\?\" + p; }
        public static string Short(string p) { return p.StartsWith(@"\\?\") ? p.Substring(4) : p; }

        public static string Clean(string p) { return System.IO.Path.GetFullPath(p).TrimEnd('\\'); }

        // True when 'p' is strictly inside 'root'.
        public static bool Inside(string p, string root)
        {
            if (string.IsNullOrEmpty(p) || string.IsNullOrEmpty(root)) return false;
            return p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }
        public static bool Same(string a, string b)
        {
            if (a == null || b == null) return false;      // a drive root has no parent
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        public static bool IsLink(string p)
        {
            try { return (File.GetAttributes(Long(p)) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }   // unreadable: treat as unsafe
        }
        public static bool FolderExists(string p) { return Directory.Exists(Long(p)); }
    }

    public class Stats
    {
        public long Size; public int Files; public DateTime Newest = DateTime.MinValue;
        public bool HasProgram, Personal, Incomplete;
    }

    public static class Disk
    {
        static readonly HashSet<string> PersonalExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".sav", ".save", ".savegame", ".sl2", ".co2", ".es3", ".ess", ".fos", ".d2s", ".rxdata", ".rvdata2", ".savx", ".gvas", ".kdbx", ".wallet", ".pfx", ".pem", ".key", ".docx", ".xlsx", ".pptx", ".doc", ".xls",
            ".psd", ".ai", ".blend", ".prproj", ".aep", ".drp", ".pst", ".ost", ".enl", ".aup", ".aup3" };
        static readonly Regex PersonalName = new Regex(
            @"^(save|saves|saved|savegames?|savedata|savedgames)|wallet|keystore|backup|replay|screenshot|recording|^profiles?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static DateTime Touched(FileSystemInfo f)
        {
            return f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime;
        }

        // Visits every file below dir. Never follows junctions or symbolic links.
        // enter(directory, children) returns false to skip a directory's whole subtree.
        public static bool Walk(string dir, Func<bool> cancel, Action<FileInfo> file, Func<DirectoryInfo, List<FileSystemInfo>, bool> enter)
        {
            bool complete = true;
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(Sys.Long(dir)));
            while (stack.Count > 0)
            {
                if (cancel != null && cancel()) return false;
                var d = stack.Pop();
                var kids = new List<FileSystemInfo>();
                try { foreach (var k in d.EnumerateFileSystemInfos()) kids.Add(k); }
                catch (Exception) { complete = false; }
                if (enter != null && !enter(d, kids)) continue;
                foreach (var k in kids)
                {
                    try
                    {
                        var sub = k as DirectoryInfo;
                        if (sub != null)
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sub);
                        }
                        else if (file != null) file((FileInfo)k);
                    }
                    catch (Exception) { complete = false; }
                }
            }
            return complete;
        }

        public static Stats Measure(string dir, Func<bool> cancel)
        {
            var s = new Stats();
            bool ok = Walk(dir, cancel, f =>
            {
                s.Files++; s.Size += f.Length;
                var t = Touched(f);
                if (t > s.Newest) s.Newest = t;
                var e = f.Extension.ToLowerInvariant();
                if (e == ".exe" || e == ".dll" || e == ".sys") s.HasProgram = true;
                if (PersonalExt.Contains(e) || PersonalName.IsMatch(f.Name)) s.Personal = true;
            }, (d, kids) =>
            {
                if (PersonalName.IsMatch(d.Name)) s.Personal = true;
                return true;
            });
            s.Incomplete = !ok;
            return s;
        }
    }

    // Everything that shows a program is still on this PC.
    public class Evidence
    {
        public readonly HashSet<string> Norms = new HashSet<string>();
        public readonly HashSet<string> Tokens = new HashSet<string>();
        public readonly List<string> Paths = new List<string>();

        static readonly HashSet<string> Generic = new HashSet<string>((
            "launcher updater update setup install installer uninstall uninstaller program programs files file software studio studios " +
            "games game gaming entertainment company corporation corp limited technologies technology tech interactive digital group " +
            "client server service services helper host app apps application applications data common tools tool utility utilities " +
            "driver drivers system windows microsoft user users local roaming local appdata version english free edition home desktop " +
            "manager center control video audio media player music photo viewer editor online network web browser support team " +
            "bin build release x64 x86 win64 win32 amd64 current main shared package packages runtime redistributable library core " +
            "backup backups downloads documents pictures videos cache temp logs plugin plugins extension framework engine space station " +
            "computer electronics international global world with from for the and inc llc ltd gmbh com org net electron resources " +
            "steam steamapps epic").Split(' '));

        public static string Norm(string s)
        {
            var b = new StringBuilder();
            foreach (var c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) b.Append(c);
            return b.ToString();
        }
        public static IEnumerable<string> Split(string s)
        {
            return Regex.Split((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{M}\p{N}]+")
                .Where(t => t.Length >= 4 && !Generic.Contains(t) && !t.All(char.IsDigit));
        }

        public void AddName(string name)
        {
            var n = Norm(name);
            if (n.Length < 2 || Generic.Contains(n)) return;
            Norms.Add(n);
            // "Live App 2.1 (64-bit)" must also match folders named "liveapp" or "liveapp-updater".
            var bare = Norm(Regex.Replace(Regex.Replace(name, @"\([^)]*\)", " "), @"\s(v|version|build)?\s*\d[\d.]*.*$", "", RegexOptions.IgnoreCase));
            if (bare.Length >= 3 && !Generic.Contains(bare)) Norms.Add(bare);
            foreach (var t in Split(name)) Tokens.Add(t);
        }

        // Registers a path that exists, plus the folder names that lead to it.
        public void AddPath(string p)
        {
            try
            {
                p = Sys.Clean(p);
                Paths.Add(p);
                if (Sys.Inside(p, Sys.Folder(Environment.SpecialFolder.Windows))) return;
                var profile = Sys.Folder(Environment.SpecialFolder.UserProfile);
                var rest = Sys.Inside(p, profile) ? p.Substring(profile.Length) : p.Substring(System.IO.Path.GetPathRoot(p).Length);
                foreach (var part in rest.Split('\\')) AddName(Regex.Replace(part, @"\.(exe|dll|sys)$", "", RegexOptions.IgnoreCase));
            }
            catch (Exception) { }
        }

        public static string ExeFrom(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (cmd.StartsWith(@"\??\")) cmd = cmd.Substring(4);
            var m = Regex.Match(cmd, "^\"([^\"]+)\"");
            var p = m.Success ? m.Groups[1].Value : null;
            if (p == null)
            {
                m = Regex.Match(cmd, @"^(.+?\.(exe|dll|sys|ico))", RegexOptions.IgnoreCase);
                p = m.Success ? m.Groups[1].Value : cmd;
            }
            return Regex.IsMatch(p, @"^[a-zA-Z]:\\") ? p : null;
        }
        static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }

        public bool Matches(string folder)
        {
            if (Paths.Any(p => Sys.Same(p, folder) || Sys.Inside(p, folder))) return true;
            var name = System.IO.Path.GetFileName(folder);
            if (MatchesName(name)) return true;
            // A vendor folder is in use when any product folder inside it is.
            try
            {
                foreach (var d in new DirectoryInfo(folder).GetDirectories().Take(60))
                {
                    var n = Norm(d.Name);
                    if (n.Length >= 5 && !Generic.Contains(n) && Norms.Contains(n)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public bool MatchesName(string name)
        {
            var f = Norm(name);
            if (Norms.Contains(f)) return true;
            foreach (var e in Norms)
            {
                if (e.Length >= 5 && f.Contains(e)) return true;
                if (f.Length >= 4 && !Generic.Contains(f) && e.Contains(f)) return true;
            }
            return Split(name).Any(t => Tokens.Contains(t) || Norms.Contains(t));
        }

        // ---- collectors -------------------------------------------------

        public static Evidence FromSystem(List<string> shortcutRoots)
        {
            var ev = new Evidence();
            Try(ev.ReadUninstall); Try(ev.ReadStoreApps); Try(ev.ReadServices); Try(ev.ReadRunKeys);
            Try(ev.ReadProcesses); Try(ev.ReadSteam); Try(ev.ReadEpic);
            Try(() => ev.ReadShortcuts(shortcutRoots));
            return ev;
        }
        static void Try(Action a) { try { a(); } catch (Exception) { } }

        static IEnumerable<RegistryKey> Subkeys(RegistryHive hive, RegistryView view, string path)
        {
            using (var b = RegistryKey.OpenBaseKey(hive, view))
            using (var k = b.OpenSubKey(path))
            {
                if (k == null) yield break;
                foreach (var n in k.GetSubKeyNames())
                {
                    RegistryKey s = null;
                    try { s = k.OpenSubKey(n); } catch (Exception) { }
                    if (s == null) continue;
                    using (s) yield return s;
                }
            }
        }

        void ReadUninstall()
        {
            const string u = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            var all = Subkeys(RegistryHive.LocalMachine, RegistryView.Registry64, u)
                .Concat(Subkeys(RegistryHive.LocalMachine, RegistryView.Registry32, u))
                .Concat(Subkeys(RegistryHive.CurrentUser, RegistryView.Default, u));
            foreach (var k in all)
            {
                var name = k.GetValue("DisplayName") as string;
                var paths = new[] {
                    ExeFrom(k.GetValue("InstallLocation") as string),
                    ExeFrom(k.GetValue("DisplayIcon") as string),
                    ExeFrom(k.GetValue("UninstallString") as string)
                }.Where(p => p != null && p.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0).ToList();
                var alive = paths.Where(Exists).ToList();
                // The entry points at files that are all gone: the program is not here any more.
                if (paths.Count > 0 && alive.Count == 0) continue;
                AddName(name);
                AddName(k.GetValue("Publisher") as string);
                AddName(System.IO.Path.GetFileName(k.Name));
                foreach (var p in alive) AddPath(p);
            }
        }

        void ReadStoreApps()
        {
            const string p = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            foreach (var k in Subkeys(RegistryHive.CurrentUser, RegistryView.Default, p))
            {
                AddName(System.IO.Path.GetFileName(k.Name).Split('_')[0]);
                var d = k.GetValue("DisplayName") as string;
                if (d != null && !d.StartsWith("@")) AddName(d);
            }
        }

        void ReadServices()
        {
            foreach (var k in Subkeys(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services"))
            {
                var p = ExeFrom(k.GetValue("ImagePath") as string);
                if (p != null && Exists(p)) AddPath(p);
            }
        }

        void ReadRunKeys()
        {
            const string run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
            foreach (var v in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (var h in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    using (var b = RegistryKey.OpenBaseKey(h, v))
                    using (var k = b.OpenSubKey(run))
                    {
                        if (k == null) continue;
                        foreach (var n in k.GetValueNames())
                        {
                            var p = ExeFrom(k.GetValue(n) as string);
                            if (p != null && Exists(p)) AddPath(p);
                        }
                    }
        }

        void ReadProcesses()
        {
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    AddName(p.ProcessName);
                    try { AddPath(p.MainModule.FileName); } catch (Exception) { }
                }
        }

        void ReadSteam()
        {
            string steam = null;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                if (k != null) steam = k.GetValue("SteamPath") as string;
            if (steam == null) return;
            steam = steam.Replace('/', '\\');
            var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steam };
            var vdf = System.IO.Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (var lib in libs)
            {
                var apps = System.IO.Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                    foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"(?:name|installdir)\"\\s+\"([^\"]+)\""))
                        AddName(m.Groups[1].Value);
            }
        }

        void ReadEpic()
        {
            var dir = System.IO.Path.Combine(Sys.Folder(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir, "*.item"))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"(DisplayName|InstallLocation)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                {
                    var v = m.Groups[2].Value.Replace(@"\\", @"\").Replace("/", @"\");
                    if (m.Groups[1].Value == "DisplayName") AddName(v); else if (Directory.Exists(v)) AddPath(v);
                }
        }

        void ReadShortcuts(List<string> roots)
        {
            foreach (var s in Shortcuts.All(roots, null))
                if (s.Target.Length > 0 && Exists(s.Target)) { AddPath(s.Target); AddName(System.IO.Path.GetFileNameWithoutExtension(s.File)); }
        }

        // Folders of programs that never registered an uninstaller (portable apps, other drives).
        public Evidence WithProgramFolders(IEnumerable<string> programRoots, Func<bool> cancel)
        {
            var ev = new Evidence();
            ev.Norms.UnionWith(Norms); ev.Tokens.UnionWith(Tokens); ev.Paths.AddRange(Paths);
            foreach (var r in programRoots)
                Try(() => { foreach (var d in Directory.GetDirectories(r)) if (HasExe(d, 2)) ev.AddName(System.IO.Path.GetFileName(d)); });
            var sysDrive = System.IO.Path.GetPathRoot(Sys.Folder(Environment.SpecialFolder.Windows));
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && !Sys.Same(d.Name, sysDrive)))
                Try(() =>
                {
                    foreach (var a in Directory.GetDirectories(drive.Name))
                    {
                        if (cancel != null && cancel()) return;
                        ev.AddName(System.IO.Path.GetFileName(a));
                        Try(() => { foreach (var b in Directory.GetDirectories(a)) ev.AddName(System.IO.Path.GetFileName(b)); });
                    }
                });
            return ev;
        }
        static bool HasExe(string dir, int depth)
        {
            try
            {
                if (Directory.EnumerateFiles(dir, "*.exe").Any()) return true;
                return depth > 0 && Directory.EnumerateDirectories(dir).Any(d => HasExe(d, depth - 1));
            }
            catch (Exception) { return true; }
        }
    }

    public class Shortcut { public string File, Target; }

    public static class Shortcuts
    {
        public static IEnumerable<Shortcut> All(List<string> roots, Func<bool> cancel)
        {
            var files = new List<string>();
            foreach (var r in roots)
                if (Directory.Exists(r))
                    Disk.Walk(r, cancel, f => { if (f.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) files.Add(Sys.Short(f.FullName)); }, null);
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) yield break;
            var shell = Activator.CreateInstance(type);
            foreach (var f in files)
            {
                string target = null;
                try
                {
                    var lnk = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { f });
                    target = lnk.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null) as string;
                    Marshal.FinalReleaseComObject(lnk);
                }
                catch (Exception) { }
                if (target != null) yield return new Shortcut { File = f, Target = target };
            }
            Marshal.FinalReleaseComObject(shell);
        }

        public static bool IsBroken(string target)
        {
            if (!Regex.IsMatch(target ?? "", @"^[a-zA-Z]:\\") || target.Contains("?")) return false;  // store apps, network, unreadable
            try
            {
                var drive = new DriveInfo(target.Substring(0, 1));
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) return false;               // unplugged drive is not "gone"
            }
            catch (Exception) { return false; }
            var other = target.IndexOf(@"\Program Files (x86)\", StringComparison.OrdinalIgnoreCase) >= 0
                ? Regex.Replace(target, @"\\Program Files \(x86\)\\", @"\Program Files\", RegexOptions.IgnoreCase)
                : Regex.Replace(target, @"\\Program Files\\", @"\Program Files (x86)\", RegexOptions.IgnoreCase);
            foreach (var t in new[] { target, other })
            {
                if (File.Exists(t) || Directory.Exists(t)) return false;
                // Folder unreadable without admin rights: cannot tell, so do not call it broken.
                try { var d = System.IO.Path.GetDirectoryName(t); if (d != null && Directory.Exists(d)) Directory.GetFiles(d); }
                catch (Exception) { return false; }
            }
            return true;
        }
    }

    public class Scanner
    {
        public List<string> DataRoots = new List<string>();
        public List<string> ProgramRoots = new List<string>();
        public List<string> ShortcutRoots = new List<string>();
        public List<string> UnusedFolders = new List<string>();
        public int UnusedDays = 180;
        public long UnusedMinSize = 50L << 20;
        public Evidence Known;                       // tests inject this
        public bool IncludeOtherPrograms = true;
        public volatile bool Cancelled;
        public Action<string> Progress = delegate { };

        public const int ActiveDays = 14, QuietDays = 90;

        static readonly HashSet<string> Protected = new HashSet<string>((
            "packages|programs|temp|tmp|cache|common files|package cache|nvidia|nvidia corporation|intel|amd|realtek|publishers|virtualstore|" +
            "connecteddevicesplatform|comms|d3dscache|crashdumps|internet explorer|reference assemblies|msbuild|dotnet|modifiablewindowsapps|" +
            "uninstall information|installshield installation information|softwaredistribution|usoprivate|usoshared|ssh|templates|start menu|" +
            "desktop|documents|history|temporary internet files|application data|placeholdertilelogofolder|squirreltemp|" +
            "toastnotificationmanagercompat|peerdistrepub|diagnostics|elevateddiagnostics|asp.net|whesvc|crossdevice|uwp|xboxservice|" +
            "notepad|onedrive|speech|difx|google|mozilla|identities|apple|apple computer|tidyup|uniqueid|pip|npm|npm-cache").Split('|'), StringComparer.OrdinalIgnoreCase);
        static readonly Regex Valuable = new Regex("trezor|ledger|wallet|exodus|electrum|bitcoin|ethereum|metamask|keepass|bitwarden|1password|authy",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsProtected(string name)
        {
            return Protected.Contains(name) || Regex.IsMatch(name, @"^(microsoft|windows|regid\.|claude|intel package cache|ntuser)", RegexOptions.IgnoreCase);
        }

        public static Scanner ForThisPc()
        {
            var s = new Scanner();
            s.DataRoots.Add(Sys.Folder(Environment.SpecialFolder.ApplicationData));
            s.DataRoots.Add(Sys.Folder(Environment.SpecialFolder.LocalApplicationData));
            s.DataRoots.Add(Sys.Folder(Environment.SpecialFolder.CommonApplicationData));
            s.ProgramRoots.Add(Sys.Folder(Environment.SpecialFolder.ProgramFiles));
            s.ProgramRoots.Add(Sys.Folder(Environment.SpecialFolder.ProgramFilesX86));
            s.ShortcutRoots.Add(Sys.Folder(Environment.SpecialFolder.StartMenu));
            s.ShortcutRoots.Add(Sys.Folder(Environment.SpecialFolder.CommonStartMenu));
            s.ShortcutRoots.Add(Sys.Folder(Environment.SpecialFolder.DesktopDirectory));
            s.ShortcutRoots.Add(Sys.Folder(Environment.SpecialFolder.CommonDesktopDirectory));
            foreach (var f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic })
                s.UnusedFolders.Add(Sys.Folder(f));
            s.UnusedFolders.Insert(0, System.IO.Path.Combine(Sys.Folder(Environment.SpecialFolder.UserProfile), "Downloads"));
            foreach (var list in new[] { s.DataRoots, s.ProgramRoots, s.ShortcutRoots, s.UnusedFolders })
            {
                var good = list.Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).Select(Sys.Clean).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                list.Clear(); list.AddRange(good);
            }
            return s;
        }

        bool Stop() { return Cancelled; }

        // ---- junk ---------------------------------------------------------

        public List<Item> JunkTargets()
        {
            var local = Sys.Folder(Environment.SpecialFolder.LocalApplicationData);
            var win = Sys.Folder(Environment.SpecialFolder.Windows);
            var data = Sys.Folder(Environment.SpecialFolder.CommonApplicationData);
            var r = new List<Item>();
            Action<string, string, int, bool, bool, string[]> add = (key, path, days, admin, pick, procs) =>
            {
                if (!Directory.Exists(path) || Sys.IsLink(path)) return;
                var it = new Item { Cat = Category.Junk, Mode = Mode.ClearContents, TitleKey = "junk." + key, Path = Sys.Clean(path),
                    MinAgeDays = days, NeedsAdmin = admin, Level = pick ? Level.Safe : Level.Check, BlockedBy = procs ?? new string[0] };
                it.Notes.Add(new Note("junk." + key + ".note", days));
                r.Add(it);
            };
            add("temp", System.IO.Path.Combine(local, "Temp"), 3, false, true, null);
            add("wintemp", System.IO.Path.Combine(win, "Temp"), 3, true, true, null);
            add("dumps", System.IO.Path.Combine(local, "CrashDumps"), 0, false, true, null);
            add("wer", System.IO.Path.Combine(data, @"Microsoft\Windows\WER\ReportArchive"), 0, true, true, null);
            add("wer", System.IO.Path.Combine(data, @"Microsoft\Windows\WER\ReportQueue"), 0, true, true, null);
            foreach (var b in new[] { new[] { @"Google\Chrome", "chrome" }, new[] { @"Microsoft\Edge", "msedge" }, new[] { @"BraveSoftware\Brave-Browser", "brave" } })
            {
                var ud = System.IO.Path.Combine(local, b[0], "User Data");
                if (!Directory.Exists(ud)) continue;
                string[] profiles;
                try { profiles = Directory.GetDirectories(ud); } catch (Exception) { continue; }
                foreach (var p in profiles.Where(x => Regex.IsMatch(System.IO.Path.GetFileName(x), @"^(Default|Profile \d+)$")))
                    foreach (var c in new[] { @"Cache\Cache_Data", "Code Cache" })
                        add("browser", System.IO.Path.Combine(p, c), 0, false, true, new[] { b[1] });
            }
            var ff = System.IO.Path.Combine(local, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff))
                foreach (var p in Directory.GetDirectories(ff)) add("browser", System.IO.Path.Combine(p, "cache2"), 0, false, true, new[] { "firefox" });
            add("shader", System.IO.Path.Combine(local, "D3DSCache"), 7, false, false, null);
            add("shader", System.IO.Path.Combine(local, @"NVIDIA\DXCache"), 7, false, false, null);
            add("dev", System.IO.Path.Combine(local, @"pip\cache"), 0, false, false, new[] { "pip" });
            add("dev", System.IO.Path.Combine(local, @"npm-cache\_cacache"), 0, false, false, new[] { "npm" });
            add("wu", System.IO.Path.Combine(win, @"SoftwareDistribution\Download"), 14, true, false, null);
            return r;
        }

        public List<Item> ScanJunk()
        {
            var r = new List<Item>();
            foreach (var it in JunkTargets())
            {
                if (Cancelled) return r;
                Progress(it.Path);
                foreach (var e in Cleaner.OldEntries(it, Stop)) it.Size += e.Value;
                if (it.Size == 0) continue;
                it.Selected = it.Level == Level.Safe && (!it.NeedsAdmin || Sys.IsAdmin);
                r.Add(it);
            }
            var bin = Cleaner.BinSize();
            if (bin > 0)
            {
                var it = new Item { Cat = Category.Junk, Mode = Mode.EmptyBin, TitleKey = "junk.bin", Size = bin, Level = Level.Check };
                it.Notes.Add(new Note("junk.bin.note"));
                r.Add(it);
            }
            return r;
        }

        // ---- leftovers ----------------------------------------------------

        public List<Item> ScanLeftovers()
        {
            var r = new List<Item>();
            Progress(L.T("scan.installed"));
            var strong = Known ?? Evidence.FromSystem(ShortcutRoots);
            // Reading the installed list failed: without it every folder would look like a leftover.
            if (strong.Norms.Count == 0) return r;
            var wide = strong;
            if (IncludeOtherPrograms)
            {
                var extra = ProgramRoots.Concat(DataRoots.Select(d => System.IO.Path.Combine(d, "Programs"))).Where(Directory.Exists).ToList();
                wide = strong.WithProgramFolders(extra, Stop);
            }
            foreach (var root in DataRoots) FolderLeftovers(root, wide, false, r);
            foreach (var root in ProgramRoots) FolderLeftovers(root, strong, true, r);
            foreach (var s in Shortcuts.All(ShortcutRoots, Stop))
            {
                if (Cancelled) return r;
                if (!Shortcuts.IsBroken(s.Target)) continue;
                var fi = new FileInfo(s.File);
                var it = new Item { Cat = Category.Leftover, Mode = Mode.RecycleFile, Path = s.File, Name = System.IO.Path.GetFileNameWithoutExtension(s.File),
                    Size = fi.Length, LastUsed = fi.LastWriteTime, Level = Level.Likely,
                    NeedsAdmin = !Sys.Inside(s.File, Sys.Folder(Environment.SpecialFolder.UserProfile)) };
                it.Notes.Add(new Note("note.shortcut", s.Target));
                r.Add(it);
            }
            return r;
        }

        void FolderLeftovers(string root, Evidence ev, bool programFiles, List<Item> r)
        {
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); } catch (Exception) { return; }
            var self = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var d in dirs)
            {
                if (Cancelled) return;
                var name = System.IO.Path.GetFileName(d);
                if (IsProtected(name) || Sys.IsLink(d) || Sys.Inside(self, d)) continue;
                if ((File.GetAttributes(d) & FileAttributes.System) != 0) continue;
                Progress(d);
                if (ev.Matches(d)) continue;
                var s = Disk.Measure(d, Stop);
                if (Cancelled) return;
                var newest = s.Files > 0 ? s.Newest : Directory.GetLastWriteTime(d);
                if ((DateTime.Now - newest).TotalDays < ActiveDays) continue;    // something still writes here
                var it = new Item { Cat = Category.Leftover, Mode = Mode.RecycleFolder, Path = d, Name = name, Size = s.Size,
                    LastUsed = newest, Level = Level.Likely,
                    NeedsAdmin = programFiles || Sys.Same(root, Sys.Folder(Environment.SpecialFolder.CommonApplicationData)) };
                it.Notes.Add(new Note(s.Files == 0 ? "note.empty" : "note.noprogram"));
                Action<string> check = k => { it.Level = Level.Check; it.Notes.Add(new Note(k)); };
                if (Valuable.IsMatch(name)) check("note.valuable");
                if (s.Personal) check("note.personal");
                if (s.HasProgram) check("note.hasexe");
                if (s.Incomplete) check("note.incomplete");
                if (Evidence.Norm(name).Length < 4 || Regex.IsMatch(name, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}")) check("note.unclear");
                if (s.Files > 0 && (DateTime.Now - newest).TotalDays < QuietDays) check("note.recent");
                r.Add(it);
            }
        }

        // ---- unused files -------------------------------------------------

        static readonly HashSet<string> SkipDirs = new HashSet<string>(
            "windows|program files|program files (x86)|programdata|appdata|$recycle.bin|system volume information|steamapps|steamlibrary|node_modules|.git|recovery".Split('|'),
            StringComparer.OrdinalIgnoreCase);

        public List<Item> ScanUnused()
        {
            var r = new List<Item>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            var limit = DateTime.Now.AddDays(-UnusedDays);
            foreach (var root in UnusedFolders)
            {
                if (!Directory.Exists(root)) continue;
                var top = Sys.Clean(root);
                Disk.Walk(root, Stop, f =>
                {
                    if (f.Length < UnusedMinSize) return;
                    if ((f.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0) return;
                    if (((int)f.Attributes & 0x441000) != 0) return;            // cloud-only file, takes no space here
                    var used = Disk.Touched(f);
                    if (f.LastAccessTime > used) used = f.LastAccessTime;
                    if (used > limit) return;
                    var p = Sys.Short(f.FullName);
                    if (!seen.Add(p)) return;
                    var it = new Item { Cat = Category.Unused, Mode = Mode.RecycleFile, Path = p, Name = f.Name, Size = f.Length, LastUsed = used, Level = Level.Check };
                    it.Notes.Add(new Note(Regex.IsMatch(f.Extension, @"^\.(exe|msi|iso|zip|rar|7z)$", RegexOptions.IgnoreCase) ? "note.installer" : "note.old"));
                    if (Sys.Inside(p, oneDrive)) it.Notes.Add(new Note("note.onedrive"));
                    r.Add(it);
                }, (d, kids) =>
                {
                    Progress(Sys.Short(d.FullName));
                    if (Sys.Same(Sys.Short(d.FullName), top)) return true;
                    if (SkipDirs.Contains(d.Name)) return false;
                    // Folders holding .dll files are programs or games; one old file there is not "unused".
                    return !kids.Any(k => k.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase));
                });
            }
            return r;
        }
    }

    public enum Outcome { Done, Partial, Failed, Skipped }
    public class Result { public Item Item; public Outcome Outcome; public long Freed; public string Key; }

    public class Cleaner
    {
        readonly Scanner scanner;
        readonly string log;
        public Cleaner(Scanner s, string logFile) { scanner = s; log = logFile; }

        public Result Run(Item it)
        {
            Result r;
            try
            {
                var refuse = Refuse(it);
                if (refuse != null) r = new Result { Item = it, Outcome = Outcome.Skipped, Key = refuse };
                else if (it.Mode == Mode.EmptyBin) r = EmptyBin(it);
                else if (it.Mode == Mode.ClearContents) r = Clear(it);
                else r = Recycle(it);
            }
            catch (Exception) { r = new Result { Item = it, Outcome = Outcome.Failed, Key = "err.failed" }; }
            try
            {
                if (log != null)
                    File.AppendAllText(log, string.Format("{0:yyyy-MM-dd HH:mm:ss}\t{1}\t{2}\t{3}\t{4}\t{5}\r\n",
                        DateTime.Now, it.Mode, r.Outcome, r.Freed, it.Path, r.Key), Encoding.UTF8);
            }
            catch (Exception) { }
            return r;
        }

        // Every rule is checked again right before deleting. Returns a message key, or null when allowed.
        public string Refuse(Item it)
        {
            if (it.Mode == Mode.EmptyBin) return null;
            if (string.IsNullOrEmpty(it.Path) || !Sys.Same(Sys.Clean(it.Path), it.Path)) return "err.unsafe";
            if (it.Mode == Mode.ClearContents)
            {
                if (!scanner.JunkTargets().Any(j => Sys.Same(j.Path, it.Path))) return "err.unsafe";
                foreach (var n in it.BlockedBy)
                {
                    var running = Process.GetProcessesByName(n);
                    foreach (var p in running) p.Dispose();
                    if (running.Length > 0) return "err.running";
                }
                return it.NeedsAdmin && !Sys.IsAdmin ? "err.admin" : null;
            }
            if (it.Mode == Mode.RecycleFolder)
            {
                if (!Sys.FolderExists(it.Path)) return "err.gone";
                var parent = System.IO.Path.GetDirectoryName(it.Path);
                if (!scanner.DataRoots.Concat(scanner.ProgramRoots).Any(x => Sys.Same(x, parent))) return "err.unsafe";
                if (Scanner.IsProtected(System.IO.Path.GetFileName(it.Path)) || Sys.IsLink(it.Path)) return "err.unsafe";
                var now = Disk.Measure(it.Path, null);
                if (now.Files > 0 && it.LastUsed.HasValue && now.Newest > it.LastUsed.Value) return "err.changed";
                return it.NeedsAdmin && !Sys.IsAdmin ? "err.admin" : null;
            }
            // single files
            if (!File.Exists(it.Path)) return "err.gone";
            if (Sys.IsLink(it.Path)) return "err.unsafe";
            var fi = new FileInfo(it.Path);
            if (it.Cat == Category.Leftover)
            {
                if (!fi.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return "err.unsafe";
                if (!scanner.ShortcutRoots.Any(x => Sys.Inside(it.Path, x))) return "err.unsafe";
            }
            else
            {
                if (!scanner.UnusedFolders.Any(x => Sys.Inside(it.Path, x))) return "err.unsafe";
                if (Disk.Touched(fi) > it.LastUsed.Value || fi.Length != it.Size) return "err.changed";
            }
            return it.NeedsAdmin && !Sys.IsAdmin ? "err.admin" : null;
        }

        // Top-level entries whose whole content is older than the limit, with sizes.
        public static List<KeyValuePair<FileSystemInfo, long>> OldEntries(Item it, Func<bool> cancel)
        {
            var r = new List<KeyValuePair<FileSystemInfo, long>>();
            var limit = DateTime.Now.AddDays(-it.MinAgeDays);
            FileSystemInfo[] kids;
            try { kids = new DirectoryInfo(Sys.Long(it.Path)).GetFileSystemInfos(); } catch (Exception) { return r; }
            foreach (var k in kids)
            {
                if (cancel != null && cancel()) return r;
                try
                {
                    if ((k.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var f = k as FileInfo;
                    if (f != null)
                    {
                        if (it.MinAgeDays == 0 || Disk.Touched(f) < limit) r.Add(new KeyValuePair<FileSystemInfo, long>(f, f.Length));
                        continue;
                    }
                    var s = Disk.Measure(Sys.Short(k.FullName), cancel);
                    var newest = Disk.Touched(k) > s.Newest ? Disk.Touched(k) : s.Newest;
                    if (it.MinAgeDays == 0 || (!s.Incomplete && newest < limit)) r.Add(new KeyValuePair<FileSystemInfo, long>(k, s.Size));
                }
                catch (Exception) { }
            }
            return r;
        }

        Result Clear(Item it)
        {
            long freed = 0; int failed = 0;
            foreach (var e in OldEntries(it, null))
            {
                var f = e.Key as FileInfo;
                if (f != null) DeleteFile(f, ref freed, ref failed);
                else DeleteTree((DirectoryInfo)e.Key, ref freed, ref failed);
            }
            return new Result { Item = it, Freed = freed, Outcome = failed == 0 ? Outcome.Done : freed > 0 ? Outcome.Partial : Outcome.Failed, Key = failed == 0 ? null : "err.inuse" };
        }
        static void DeleteFile(FileInfo f, ref long freed, ref int failed)
        {
            try
            {
                long n = f.Length;
                if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                f.Delete(); freed += n;
            }
            catch (Exception) { failed++; }
        }
        static void DeleteTree(DirectoryInfo d, ref long freed, ref int failed)
        {
            try
            {
                foreach (var k in d.GetFileSystemInfos())
                {
                    if ((k.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        // Removes the link itself, never what it points to.
                        if (k is DirectoryInfo) Directory.Delete(k.FullName, false); else k.Delete();
                        continue;
                    }
                    var f = k as FileInfo;
                    if (f != null) DeleteFile(f, ref freed, ref failed); else DeleteTree((DirectoryInfo)k, ref freed, ref failed);
                }
                d.Delete(false);
            }
            catch (Exception) { failed++; }
        }

        Result Recycle(Item it)
        {
            if (it.Path.Length >= 259) return new Result { Item = it, Outcome = Outcome.Skipped, Key = "err.long" };
            var op = new SHFILEOPSTRUCT
            {
                wFunc = 3,                       // FO_DELETE
                pFrom = it.Path + "\0\0",
                // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI | WANTNUKEWARNING (Windows asks if it cannot be recycled)
                fFlags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000
            };
            int code = SHFileOperation(ref op);
            bool still = it.Mode == Mode.RecycleFolder ? Sys.FolderExists(it.Path) : File.Exists(it.Path);
            if (!still) return new Result { Item = it, Outcome = Outcome.Done, Freed = it.Size };
            return new Result { Item = it, Outcome = Outcome.Failed, Key = code == 0 && op.fAnyOperationsAborted ? "err.cancelled" : "err.inuse" };
        }

        Result EmptyBin(Item it)
        {
            long before = BinSize();
            SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4);
            long after = BinSize();
            return new Result { Item = it, Freed = Math.Max(0, before - after), Outcome = after == 0 ? Outcome.Done : Outcome.Partial, Key = after == 0 ? null : "err.inuse" };
        }

        public static long BinSize()
        {
            var i = new SHQUERYRBINFO(); i.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
            return SHQueryRecycleBin(null, ref i) == 0 ? i.i64Size : 0;
        }

        // The app is built for x64 only, where these structs use natural alignment.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
    }
}
