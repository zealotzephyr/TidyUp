using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TidyUp
{
    // Works only on fake folders it creates under %TEMP%.
    // "Tests.exe shots <folder>" instead does a read-only scan of this PC and saves pictures of the window.
    public static class Tests
    {
        static int failed;
        static void Ok(bool pass, string what) { if (!pass) failed++; Console.WriteLine((pass ? "ok    " : "FAIL  ") + what); }

        static string Put(string root, string rel, int daysOld, int bytes = 1000)
        {
            var p = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, new byte[bytes]);
            var t = DateTime.Now.AddDays(-daysOld);
            File.SetCreationTime(p, t); File.SetLastWriteTime(p, t); File.SetLastAccessTime(p, t);
            return p;
        }

        [STAThread]
        public static int Main(string[] a)
        {
            if (a.Length == 2 && a[0] == "shots") return Shots(a[1]);
            var tmp = Path.Combine(Path.GetTempPath(), "TidyUpTest-" + Guid.NewGuid().ToString("N"));
            try { var t = Sys.Clean(Directory.CreateDirectory(tmp).FullName); Run(t); RunUi(t); }
            finally { try { Directory.Delete(tmp, true); } catch (Exception) { } }
            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }

        static void Run(string tmp)
        {
            foreach (var k in L.Keys)
            {
                var p = L.Pair(k);
                var h = p.Select(x => string.Join(",", Regex.Matches(x, @"\{\d\}").Cast<Match>().Select(m => m.Value).OrderBy(v => v))).ToArray();
                if (p[0].Length == 0 || p[1].Length == 0 || h[0] != h[1]) Ok(false, "string " + k);
            }
            Ok(true, "strings checked in both languages");

            var data = Path.Combine(tmp, "Data"); var outside = Path.Combine(tmp, "Outside"); var docs = Path.Combine(tmp, "Docs");
            Put(data, @"DeadApp\config.ini", 400);
            Put(data, @"LiveApp\config.ini", 400);
            Put(data, @"liveapp-updater\x.bin", 400);
            Put(data, @"com.acmesoft.launcher\x.bin", 400);
            Put(data, @"SomeVendor\Paint Wizard\x.bin", 400);
            Put(data, @"DeadGame\Saved\slot1.sav", 400);
            Put(data, @"BusyThing\log.txt", 2);
            Put(data, @"HalfYearTool\a.txt", 40);
            Put(data, @"Trezorish\a.txt", 400);
            Put(data, @"Microsoft\a.txt", 400);
            Put(data, @"ProgInside\tool.exe", 400);
            var precious = Put(outside, "precious.txt", 400);
            Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + data + "\\LinkedDir\" \"" + outside + "\" & mklink /J \"" + data + "\\DeadApp\\inner\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true }).WaitForExit();

            var ev = new Evidence();
            ev.AddName("Live App 2.1"); ev.AddName("Acmesoft Inc."); ev.AddName("Paint Wizard");
            var s = new Scanner { Known = ev, IncludeOtherPrograms = false };
            s.DataRoots.Add(data); s.UnusedFolders.Add(docs);

            var left = s.ScanLeftovers();
            Func<string, Item> find = n => left.FirstOrDefault(i => i.Name == n);
            Ok(find("DeadApp") != null && find("DeadApp").Level == Level.Likely, "leftover of a missing program is found");
            foreach (var n in new[] { "LiveApp", "liveapp-updater", "com.acmesoft.launcher", "SomeVendor" }) Ok(find(n) == null, "installed program is kept: " + n);
            Ok(find("BusyThing") == null, "recently written folder is kept");
            Ok(find("Microsoft") == null, "protected name is kept");
            Ok(find("LinkedDir") == null, "junction is never listed");
            Ok(Directory.Exists(Path.Combine(data, "LinkedDir")), "(junction was really created)");
            foreach (var n in new[] { "DeadGame", "Trezorish", "HalfYearTool", "ProgInside" }) Ok(find(n) != null && find(n).Level == Level.Check, "marked Check first: " + n);
            Ok(left.All(i => !i.Selected), "no leftover is preselected");
            Ok(find("DeadApp").Size == 1000, "size does not count what a junction points to");

            var none = new Scanner { Known = new Evidence(), IncludeOtherPrograms = false }; none.DataRoots.Add(data);
            Ok(none.ScanLeftovers().Count == 0, "unreadable program list gives no leftovers");

            Put(docs, "old-big.zip", 400, 2 << 20); Put(docs, "new-big.zip", 5, 2 << 20); Put(docs, "old-small.txt", 400);
            Put(docs, @"Game\engine.dll", 400); Put(docs, @"Game\assets.pak", 400, 2 << 20);
            s.UnusedMinSize = 1 << 20;
            var un = s.ScanUnused();
            Ok(un.Count == 1 && un[0].Name == "old-big.zip", "only the old, large, non-program file is listed");

            var c = new Cleaner(s, Path.Combine(tmp, "log.txt"));
            Func<string, Item> fake = p => new Item { Cat = Category.Leftover, Mode = Mode.RecycleFolder, Path = p, LastUsed = DateTime.Now };
            Ok(c.Refuse(fake(outside)) == "err.unsafe", "refuses a folder outside the roots");
            Ok(c.Refuse(fake(data)) == "err.unsafe", "refuses the root itself");
            Ok(c.Refuse(fake(Path.Combine(data, "Microsoft"))) == "err.unsafe", "refuses a protected folder");
            Ok(c.Refuse(fake(Path.Combine(data, "LinkedDir"))) == "err.unsafe", "refuses a junction");
            Ok(c.Refuse(fake(data + @"\DeadApp\..\..\Outside")) == "err.unsafe", "refuses a path with ..");
            Ok(c.Refuse(fake(@"C:\Windows")) == "err.unsafe" && c.Refuse(fake(@"C:\")) == "err.unsafe", "refuses Windows and the drive root");
            Ok(c.Refuse(new Item { Cat = Category.Junk, Mode = Mode.ClearContents, Path = docs }) == "err.unsafe", "refuses to clear an unknown folder");

            File.WriteAllText(Path.Combine(data, @"HalfYearTool\new.txt"), "x");
            Ok(c.Run(find("HalfYearTool")).Key == "err.changed", "skips a folder that changed after the scan");

            var del = c.Run(find("DeadApp"));
            Ok(del.Outcome == Outcome.Done && !Directory.Exists(Path.Combine(data, "DeadApp")), "leftover is moved to the Recycle Bin");
            Ok(File.Exists(precious), "file behind a junction survives");
            Ok(c.Run(un[0]).Outcome == Outcome.Done && !File.Exists(un[0].Path), "unused file is moved to the Recycle Bin");
            Ok(InBin("DeadApp") && InBin("old-big.zip"), "both can be found in the Recycle Bin");

            var junk = Path.Combine(tmp, "Junk");
            Put(junk, "old.tmp", 10); Put(junk, "new.tmp", 0); Put(junk, @"mixed\old.txt", 10); Put(junk, @"mixed\new.txt", 0);
            var ji = new Item { Mode = Mode.ClearContents, Path = junk, MinAgeDays = 3 };
            var names = Cleaner.OldEntries(ji, null).Select(e => e.Key.Name).ToList();
            Ok(names.Count == 1 && names[0] == "old.tmp", "temp cleaning takes only entries that are old throughout");
            Ok(File.ReadAllLines(Path.Combine(tmp, "log.txt")).Length == 3, "every delete attempt is logged");
        }

        // Clicks through the real window against fake folders: scan, select, cancel, confirm.
        static void RunUi(string tmp)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var data = Path.Combine(tmp, "UiData"); var links = Path.Combine(tmp, "Links");
            Put(data, @"GoneA\a.txt", 400); Put(data, @"GoneB\a.txt", 400); Put(data, @"SoulsGame\ER0000.sl2", 400);
            Directory.CreateDirectory(links);
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic l1 = sh.CreateShortcut(Path.Combine(links, "Broken.lnk")); l1.TargetPath = Path.Combine(tmp, "nope.exe"); l1.Save();
            dynamic l2 = sh.CreateShortcut(Path.Combine(links, "Fine.lnk")); l2.TargetPath = Path.Combine(data, @"GoneB\a.txt"); l2.Save();
            var ev = new Evidence(); ev.AddName("Something Else");
            var s = new Scanner { Known = ev, IncludeOtherPrograms = false }; s.DataRoots.Add(data); s.ShortcutRoots.Add(links);
            var ui = new Ui(s, tmp); var w = ui.Window; w.ShowActivated = false; w.Show();
            Action<string> click = n => ((Button)w.FindName(n)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Action wait = () => { Pump(100); for (int i = 0; i < 100 && ui.Working; i++) Pump(100); Pump(200); };
            ((ListBox)w.FindName("Nav")).SelectedIndex = 1;
            ui.Scan(Category.Leftover); wait();
            var items = ui.Items[Category.Leftover];
            Ok(string.Join(",", items.Select(i => i.Name).OrderBy(x => x)) == "Broken,GoneA,GoneB,SoulsGame", "window lists leftovers and only the broken shortcut");
            Ok(items.First(i => i.Name == "SoulsGame").Level == Level.Check, "game save (.sl2) is marked Check first");
            Ok(!((Button)w.FindName("CleanButton")).IsEnabled, "Delete is disabled with nothing selected");
            items.First(i => i.Name == "GoneA").Selected = true;
            click("CleanButton"); click("DialogCancel"); wait();
            Ok(Directory.Exists(Path.Combine(data, "GoneA")), "Cancel deletes nothing");
            click("CleanButton"); click("DialogOk"); wait();
            Ok(!Directory.Exists(Path.Combine(data, "GoneA")), "Confirm deletes the selected folder");
            Ok(Directory.Exists(Path.Combine(data, "GoneB")) && Directory.Exists(Path.Combine(data, "SoulsGame")), "unselected folders stay");
            Ok(items.Count == 3 && ((TextBlock)w.FindName("DialogTitle")).Text == L.T("done.title"), "result is shown and the row disappears");
            ((RadioButton)w.FindName("LangEn")).IsChecked = true;
            Ok(((TextBlock)w.FindName("DialogTitle")).Text == "Finished" && File.ReadAllText(Path.Combine(tmp, "TidyUp-settings.txt")) == "en", "language switch works live and is remembered");
            w.Close();
        }

        static bool InBin(string name)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic i in shell.NameSpace(10).Items()) if (((string)i.Name).StartsWith(Path.GetFileNameWithoutExtension(name))) return true;
            return false;
        }

        // ---- pictures -------------------------------------------------------

        static void Pump(int ms)
        {
            var f = new DispatcherFrame();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; };
            t.Start(); Dispatcher.PushFrame(f);
        }
        static void Shot(Window w, string file)
        {
            Pump(400);
            var c = (FrameworkElement)w.Content;
            var b = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var d = bg.RenderOpen()) d.DrawRectangle(w.Background, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight));
            b.Render(bg); b.Render(c);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
            using (var o = File.Create(file)) e.Save(o);
        }
        static int Shots(string dir)
        {
            Directory.CreateDirectory(dir);
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var ui = new Ui(Scanner.ForThisPc(), dir);
            var w = ui.Window; w.ShowActivated = false; w.Show();
            Shot(w, Path.Combine(dir, "0-start.png"));
            var sw = Stopwatch.StartNew();
            ui.Scan(Category.Junk, Category.Leftover, Category.Unused);
            while (ui.Working && sw.Elapsed.TotalMinutes < 8) Pump(200);
            Console.WriteLine("scan seconds: " + (int)sw.Elapsed.TotalSeconds + " working=" + ui.Working);
            var nav = (ListBox)w.FindName("Nav");
            Shot(w, Path.Combine(dir, "1-junk-th.png"));
            nav.SelectedIndex = 1; Shot(w, Path.Combine(dir, "2-leftover-th.png"));
            ((RadioButton)w.FindName("LangEn")).IsChecked = true; Shot(w, Path.Combine(dir, "3-leftover-en.png"));
            nav.SelectedIndex = 2; Shot(w, Path.Combine(dir, "4-unused-en.png"));
            ui.AskClean(); Shot(w, Path.Combine(dir, "5-confirm-en.png"));     // opens the question only, nothing is confirmed
            foreach (var c in ui.Items)
                foreach (var i in c.Value.OrderByDescending(x => x.Size))
                    File.AppendAllText(Path.Combine(dir, "found.txt"), c.Key + "\t" + i.LevelName + "\t" + i.SizeText + "\t" + i.LastText + "\t" + i.Title + "\t" + i.Path + "\t" + i.NoteText + "\r\n");
            w.Close();
            return 0;
        }
    }
}
