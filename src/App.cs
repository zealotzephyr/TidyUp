using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;

[assembly: AssemblyTitle("TidyUp")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace TidyUp
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new Ui(Scanner.ForThisPc(), AppDomain.CurrentDomain.BaseDirectory).Window);
        }
    }

    public class Ui
    {
        public readonly Window Window;
        public readonly Dictionary<Category, ObservableCollection<Item>> Items = new Dictionary<Category, ObservableCollection<Item>>();
        public bool Working { get; private set; }

        readonly Scanner scanner;
        readonly string settingsFile, logFile;
        readonly HashSet<Category> scanned = new HashSet<Category>();
        Category page = Category.Junk;
        Func<string> status = () => "";
        Action confirmed;
        Action dialogText;
        string sortBy = "Size"; ListSortDirection sortDir = ListSortDirection.Descending;
        bool updatingAll;

        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        readonly ListView list; readonly CheckBox allBox; readonly Button scanButton, cleanButton;

        public Ui(Scanner s, string dataFolder)
        {
            scanner = s;
            settingsFile = Path.Combine(dataFolder, "TidyUp-settings.txt");
            logFile = Path.Combine(dataFolder, "TidyUp-log.txt");
            try { if (File.Exists(settingsFile) && File.ReadAllText(settingsFile).Trim() == "en") L.Lang = "en"; } catch (Exception) { }
            ApplyStrings();

            using (var x = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                Window = (Window)XamlReader.Load(x);
            list = Get<ListView>("List"); allBox = Get<CheckBox>("AllBox");
            scanButton = Get<Button>("ScanButton"); cleanButton = Get<Button>("CleanButton");
            foreach (Category c in Enum.GetValues(typeof(Category))) Items[c] = new ObservableCollection<Item>();

            var th = Get<RadioButton>("LangTh"); var en = Get<RadioButton>("LangEn");
            (L.Lang == "en" ? en : th).IsChecked = true;
            th.Checked += delegate { SetLanguage("th"); };
            en.Checked += delegate { SetLanguage("en"); };

            var admin = Get<Button>("AdminButton");
            admin.Visibility = Sys.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
            admin.Click += delegate { RestartAsAdmin(); };

            var nav = Get<ListBox>("Nav");
            nav.SelectionChanged += delegate
            {
                var i = nav.SelectedItem as ListBoxItem;
                if (i != null) ShowPage((Category)Enum.Parse(typeof(Category), (string)i.Tag));
            };
            scanButton.Click += delegate { if (Working) { scanner.Cancelled = true; scanButton.IsEnabled = false; } else Scan(Category.Junk, Category.Leftover, Category.Unused); };
            Get<Button>("FindUnused").Click += delegate { Scan(Category.Unused); };
            Get<Button>("AddFolder").Click += delegate { AddFolder(); };
            cleanButton.Click += delegate { AskClean(); };
            Get<Button>("DialogCancel").Click += delegate { CloseDialog(); };
            Get<Button>("DialogOk").Click += delegate { var a = confirmed; CloseDialog(); if (a != null) a(); };
            Get<MenuItem>("OpenMenu").Click += delegate { OpenLocation(list.SelectedItem as Item); };
            list.MouseDoubleClick += (o, e) => { if (e.OriginalSource is TextBlock) OpenLocation(list.SelectedItem as Item); };
            list.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(HeaderClick));
            list.KeyDown += (o, e) =>
            {
                var i = list.SelectedItem as Item;
                if (e.Key == Key.Space && i != null && !(e.OriginalSource is CheckBox)) { i.Selected = !i.Selected; e.Handled = true; }
            };
            allBox.Click += delegate
            {
                updatingAll = true;
                bool on = allBox.IsChecked == true;
                foreach (var i in Items[page]) i.Selected = on;
                updatingAll = false;
                UpdateTotals();
            };
            list.SizeChanged += delegate
            {
                double rest = list.ActualWidth - 44 - 270 - 90 - 114 - 124 - 24;
                Get<GridViewColumn>("NoteColumn").Width = Math.Max(150, rest);
            };
            Window.Closing += delegate { scanner.Cancelled = true; };
            nav.SelectedIndex = 0;
            RefreshText();
        }

        // ---- language -------------------------------------------------------

        static void ApplyStrings()
        {
            foreach (var k in L.Keys) Application.Current.Resources[k] = L.T(k);
        }

        void SetLanguage(string lang)
        {
            if (L.Lang == lang) return;
            L.Lang = lang;
            ApplyStrings();
            RefreshText();
            foreach (var c in Items.Values) foreach (var i in c) i.Refresh();
            try { File.WriteAllText(settingsFile, lang); } catch (Exception) { }
        }

        void RefreshText()
        {
            scanButton.Content = L.T(Working ? "stop" : scanned.Count > 0 ? "rescan" : "scan");
            Get<TextBlock>("Description").Text = L.T("desc." + page);
            Get<TextBlock>("Folders").Text = L.F("opt.folders", string.Join(", ", scanner.UnusedFolders));
            Get<TextBlock>("Status").Text = status();
            if (dialogText != null) dialogText();
            UpdateTotals();
        }
        void SetStatus(Func<string> s) { status = s; Get<TextBlock>("Status").Text = s(); }

        // ---- pages ----------------------------------------------------------

        void ShowPage(Category c)
        {
            page = c;
            Get<StackPanel>("Options").Visibility = c == Category.Unused ? Visibility.Visible : Visibility.Collapsed;
            list.ItemsSource = Items[c];
            Sort();
            RefreshText();
        }

        void HeaderClick(object o, RoutedEventArgs e)
        {
            var h = e.OriginalSource as GridViewColumnHeader;
            var key = h == null ? null : h.Tag as string;
            if (key == null) return;
            if (key == sortBy) sortDir = sortDir == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            else { sortBy = key; sortDir = key == "Size" ? ListSortDirection.Descending : ListSortDirection.Ascending; }
            Sort();
        }
        void Sort()
        {
            var v = CollectionViewSource.GetDefaultView(Items[page]);
            v.SortDescriptions.Clear();
            v.SortDescriptions.Add(new SortDescription(sortBy, sortDir));
        }

        void UpdateTotals()
        {
            foreach (var c in Items.Keys)
                Get<TextBlock>("Nav" + c).Text = scanned.Contains(c)
                    ? L.F("nav.count", Items[c].Count, Fmt.Size(Items[c].Sum(i => i.Size))) : L.T("nav.none");
            var sel = Picked();
            Get<TextBlock>("Selection").Text = L.F("sel", sel.Count, Fmt.Size(sel.Sum(i => i.Size)));
            cleanButton.IsEnabled = sel.Count > 0 && !Working;
            var here = Items[page];
            allBox.IsEnabled = here.Count > 0;
            allBox.IsChecked = here.Count > 0 && here.All(i => i.Selected);
            var empty = Get<TextBlock>("Empty");
            empty.Visibility = here.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = L.T(scanned.Contains(page) ? "empty.after" : Working ? "empty.scanning" : "empty.before");
        }
        List<Item> Picked() { return Items.Values.SelectMany(c => c).Where(i => i.Selected).ToList(); }

        // ---- work -----------------------------------------------------------

        void SetWorking(bool on, bool canStop)
        {
            Working = on;
            scanButton.IsEnabled = !on || canStop;
            Get<Button>("FindUnused").IsEnabled = Get<Button>("AddFolder").IsEnabled = Get<Button>("AdminButton").IsEnabled = !on;
            list.IsEnabled = !on;
            var b = Get<ProgressBar>("Busy");
            b.IsIndeterminate = on; b.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            RefreshText();
        }

        // Shell and shortcut objects need an STA thread.
        static void Background(Action a)
        {
            var t = new Thread(() => a()) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        void OnUi(Action a) { Window.Dispatcher.BeginInvoke(a); }

        public void Scan(params Category[] which)
        {
            if (Working) return;
            scanner.UnusedDays = int.Parse((string)((ComboBoxItem)Get<ComboBox>("AgeBox").SelectedItem).Tag);
            scanner.UnusedMinSize = long.Parse((string)((ComboBoxItem)Get<ComboBox>("SizeBox").SelectedItem).Tag) << 20;
            scanner.Cancelled = false;
            foreach (var c in which) { Items[c].Clear(); scanned.Remove(c); }
            SetWorking(true, true);
            int last = 0;
            scanner.Progress = p =>
            {
                int now = Environment.TickCount;
                if (now - last < 80) return;
                last = now;
                OnUi(() => { if (Working) SetStatus(() => p); });
            };
            Background(() =>
            {
                string error = null;
                try
                {
                    foreach (var c in which)
                    {
                        if (scanner.Cancelled) break;
                        var found = c == Category.Junk ? scanner.ScanJunk() : c == Category.Leftover ? scanner.ScanLeftovers() : scanner.ScanUnused();
                        var cat = c;
                        OnUi(() =>
                        {
                            foreach (var i in found)
                            {
                                i.PropertyChanged += (o, e) => { if (e.PropertyName == "Selected" && !updatingAll) UpdateTotals(); };
                                Items[cat].Add(i);
                            }
                            scanned.Add(cat);
                            UpdateTotals();
                        });
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                OnUi(() =>
                {
                    SetWorking(false, false);
                    if (error != null) SetStatus(() => L.F("scan.failed", error));
                    else if (scanner.Cancelled) SetStatus(() => L.T("scan.stopped"));
                    else
                    {
                        int n = Items.Values.Sum(c => c.Count); long size = Items.Values.Sum(c => c.Sum(i => i.Size));
                        SetStatus(() => L.F("scan.done", n, Fmt.Size(size)));
                    }
                });
            });
        }

        void AddFolder()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("opt.addtitle"), ShowNewFolderButton = false })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                if (!scanner.UnusedFolders.Any(f => Sys.Same(f, d.SelectedPath))) scanner.UnusedFolders.Add(d.SelectedPath);
            }
            RefreshText();
        }

        public void AskClean()
        {
            var sel = Picked();
            if (sel.Count == 0 || Working) return;
            var forever = sel.Where(i => i.Mode == Mode.ClearContents || i.Mode == Mode.EmptyBin).ToList();
            var bin = sel.Where(i => !forever.Contains(i)).ToList();
            int check = sel.Count(i => i.Level == Level.Check);
            ShowDialog(() =>
            {
                Get<TextBlock>("DialogTitle").Text = L.F("confirm.title", sel.Count, Fmt.Size(sel.Sum(i => i.Size)));
                var t = new List<string>();
                t.Add(string.Join("\n", sel.GroupBy(i => i.Cat).OrderBy(g => g.Key).Select(g =>
                    "• " + L.T("nav." + g.Key) + ": " + L.F("nav.count", g.Count(), Fmt.Size(g.Sum(i => i.Size))))));
                if (bin.Count > 0) t.Add(L.F("confirm.recycle", bin.Count, Fmt.Size(bin.Sum(i => i.Size))));
                if (forever.Count > 0) t.Add(L.F("confirm.forever", forever.Count, Fmt.Size(forever.Sum(i => i.Size))));
                if (forever.Any(i => i.Mode == Mode.EmptyBin)) t.Add(L.T("confirm.bin"));
                if (check > 0) t.Add(L.F("confirm.check", check));
                Get<TextBlock>("DialogBody").Text = string.Join("\n\n", t);
                Get<Button>("DialogCancel").Content = L.T("cancel");
            }, () => Clean(sel));
        }

        void Clean(List<Item> sel)
        {
            SetWorking(true, false);
            // Empty the bin first, so items recycled in this run can still be restored.
            var order = sel.OrderBy(i => i.Mode == Mode.EmptyBin ? 0 : 1).ToList();
            var cleaner = new Cleaner(scanner, logFile);
            Background(() =>
            {
                var results = new List<Result>();
                for (int n = 0; n < order.Count; n++)
                {
                    var it = order[n]; int k = n + 1;
                    OnUi(() => SetStatus(() => L.F("cleaning", k, order.Count, it.Title)));
                    results.Add(cleaner.Run(it));
                }
                OnUi(() => ShowResults(results));
            });
        }

        void ShowResults(List<Result> results)
        {
            foreach (var r in results)
            {
                if (r.Outcome == Outcome.Done || r.Key == "err.gone") Items[r.Item.Cat].Remove(r.Item);
                else { r.Item.Size = Math.Max(0, r.Item.Size - r.Freed); r.Item.Selected = false; r.Item.Refresh(); }
            }
            SetWorking(false, false);
            Func<Result, bool> forever = r => r.Item.Mode == Mode.ClearContents || r.Item.Mode == Mode.EmptyBin;
            long freed = results.Where(forever).Sum(r => r.Freed), moved = results.Where(r => !forever(r)).Sum(r => r.Freed);
            var bad = results.Where(r => r.Outcome != Outcome.Done).ToList();
            Func<string> summary = () =>
            {
                var t = new List<string>();
                if (freed > 0 || moved == 0) t.Add(L.F("done.freed", Fmt.Size(freed)));
                if (moved > 0) t.Add(L.F("done.recycled", Fmt.Size(moved)));
                return string.Join("\n", t);
            };
            SetStatus(() => summary().Replace("\n", " · "));
            ShowDialog(() =>
            {
                Get<TextBlock>("DialogTitle").Text = L.T("done.title");
                var body = summary();
                if (bad.Count > 0)
                {
                    body += "\n\n" + L.F("done.problems", bad.Count);
                    foreach (var r in bad.Take(12)) body += "\n• " + r.Item.Title + ": " + L.T(r.Key);
                    if (bad.Count > 12) body += "\n" + L.F("done.more", bad.Count - 12);
                }
                Get<TextBlock>("DialogBody").Text = body;
                Get<Button>("DialogCancel").Content = L.T("ok");
            }, null);
        }

        void ShowDialog(Action text, Action onOk)
        {
            dialogText = text; confirmed = onOk;
            text();
            Get<Button>("DialogOk").Visibility = onOk == null ? Visibility.Collapsed : Visibility.Visible;
            Get<DockPanel>("Page").IsEnabled = false;
            Get<Grid>("Dialog").Visibility = Visibility.Visible;
            Get<Button>("DialogCancel").Focus();      // the safe choice gets the keyboard focus
        }
        void CloseDialog()
        {
            Get<Grid>("Dialog").Visibility = Visibility.Collapsed;
            Get<DockPanel>("Page").IsEnabled = true;
            dialogText = null; confirmed = null;
        }

        static void OpenLocation(Item i)
        {
            if (i == null || i.Path.Length == 0) return;
            try { Process.Start("explorer.exe", "/select,\"" + i.Path + "\""); } catch (Exception) { }
        }

        void RestartAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location) { UseShellExecute = true, Verb = "runas" });
                Window.Close();
            }
            catch (Win32Exception) { }   // the user said no to the Windows prompt
        }
    }
}
