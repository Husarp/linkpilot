// The part of LinkPilot that lives in the notification area next to the clock - "the dock".
//
//   The LinkPilot icon   click: open the window. Right-click: your categories, Open, Exit.
//   One icon per pinned category (pin it in the window): click it and links switch there, with no
//   window and nothing else opening.
//
// Every switch shows a short note on screen wherever it came from - an icon here, the window,
// --switch, or "Back to normal.cmd" - because the note follows config.txt, not the click.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class Tray : ApplicationContext
{
    const string OneCopy = @"Local\BrowserSwitch.Dock";          // one dock per signed-in user
    const string OpenSignal = @"Local\BrowserSwitch.OpenWindow";
    const string QuitSignal = @"Local\BrowserSwitch.Quit";           // LinkPilotSetup.exe closes the dock with it

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

    // Starts the dock. If one is already running, asks it to open the window, and leaves.
    public static void Run(bool openWindow)
    {
        bool first;
        using (var mutex = new Mutex(true, OneCopy, out first))
        {
            if (!first)
            {
                // this copy was started by a click, so it may bring a window forward - pass that on
                if (openWindow)
                    try { AllowSetForegroundWindow(-1); EventWaitHandle.OpenExisting(OpenSignal).Set(); } catch { }
                return;
            }
            Application.Run(new Tray(openWindow));   // faults go to errors.log - set up in Main
            GC.KeepAlive(mutex);
        }
    }

    readonly Control ui = new Control();                   // lets other threads reach this one
    readonly NotifyIcon main;
    readonly Icon mainIcon;
    readonly List<NotifyIcon> pinned = new List<NotifyIcon>();
    readonly List<Icon> pinnedIcons = new List<Icon>();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly FileSystemWatcher watcher;
    readonly System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer { Interval = 250 };
    readonly Note note = new Note();
    readonly HotkeyWindow keys = new HotkeyWindow();
    readonly CopiedLinks copied = new CopiedLinks();       // cleans a copied link, while that is turned on
    readonly System.Windows.Forms.Timer updateClock = new System.Windows.Forms.Timer { Interval = 30 * 1000 };
    readonly System.Windows.Forms.Timer nextRetry = new System.Windows.Forms.Timer { Interval = 5000 };
    string announced;   // the newer version already mentioned, so it is said once
    readonly Dictionary<int, string> keyTargets = new Dictionary<int, string>();   // shortcut id -> category
    SwitchForm window;
    string lastActive, lastRules, pinnedShape = "", keysShape = "";
    bool keysPaused;
    bool nextRegistered;
    string lastNextKey = "";
    DateTime? lastNextPress;

    Tray(bool openWindow)
    {
        ui.CreateControl();
        lastActive = Config.Active;
        lastRules = RulesShape();
        // shortcuts were just suggested for an older config.txt: keep them, so they do not change
        if (Config.Suggested) { Config.Suggested = false; Config.Save(); }

        menu.Opening += (s, e) => { FillMenu(); e.Cancel = false; };
        Ui.StyleMenu(menu);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += SystemAppearanceChanged;
        using (var picture = typeof(Tray).Assembly.GetManifestResourceStream("LinkPilot.Tray.ico"))
            mainIcon = picture == null ? Icon.ExtractAssociatedIcon(Application.ExecutablePath)
                                       : new Icon(picture, SystemInformation.SmallIconSize);
        main = new NotifyIcon { Icon = mainIcon, ContextMenuStrip = menu, Visible = true };
        main.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenWindow(); };
        Pin();
        Tips();
        keys.Pressed += Pressed;
        nextRetry.Tick += delegate { RegisterNext(); };
        RegisterKeys();
        copied.Cleaned += changes => { if (!Config.QuietCleaning) note.Say("Copied link cleaned", changes, null); };
        if (!Config.Paused) FileIcon.Update();

        // after an update: say which version runs now (the first run of all says nothing)
        if (Config.LastVersion != Updater.Current)
        {
            bool updated = Config.LastVersion.Length > 0;
            Config.LastVersion = Updater.Current;
            Config.Save();
            if (updated && !Config.Paused) note.Say("LinkPilot updated", "Now version " + Updater.Current, null);
        }
        // updates: the question to GitHub 30 seconds after starting (the network may not be up yet
        // at sign-in), then every 6 hours - and whenever the window comes to the front (MakeWindow)
        Updater.Owner = ui;
        Updater.Quit = Exit;
        Updater.Changed += Announce;
        Updater.RemoveOldDownloads();
        updateClock.Tick += delegate { updateClock.Interval = 6 * 3600 * 1000; Updater.AutoCheck(); };
        updateClock.Start();

        // config.txt also changes from outside: other copies of this program (--switch, --reset) and
        // by hand. Writes come in bursts, so wait a moment for it to settle before reading.
        watcher = new FileSystemWatcher(Config.Dir, "config.txt") { SynchronizingObject = ui };
        FileSystemEventHandler changed = (s, e) => { settle.Stop(); settle.Start(); };
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Renamed += (s, e) => { settle.Stop(); settle.Start(); };
        watcher.EnableRaisingEvents = true;
        settle.Tick += (s, e) => { settle.Stop(); FileChanged(); };

        // a copy started from the Start menu or the Desktop asks this one to open the window
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, OpenSignal);
        new Thread(() => { while (signal.WaitOne()) ui.BeginInvoke((MethodInvoker)OpenWindow); }) { IsBackground = true }.Start();
        // the Setup asks it to exit before it replaces the program, so the icons go cleanly
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitSignal);
        new Thread(() => { while (quit.WaitOne()) ui.BeginInvoke((MethodInvoker)Exit); }) { IsBackground = true }.Start();

        if (openWindow) OpenWindow();
        else
        {
            // the window is made (hidden) a few seconds after the dock starts, so opening it is instant
            var later = new System.Windows.Forms.Timer { Interval = 4000 };
            later.Tick += delegate { later.Stop(); later.Dispose(); if (window == null) { MakeWindow(); window.Prepare(); } };
            later.Start();
        }
    }

    void MakeWindow()
    {
        window = new SwitchForm();
        window.Saved = Refresh;                          // its own changes reach the dock at once
        window.PauseShortcuts = PauseKeys;
        window.ShortcutFree = keys.IsFree;
        window.ClosedByYou = SayWhereItIs;               // closing only hides it
        window.CameBack = delegate { RequestAppearanceRefresh(); Updater.AutoCheck(); };
        window.AppearanceChanged = RequestAppearanceRefresh;
    }

    void SystemAppearanceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        RequestAppearanceRefresh();
    }

    void RequestAppearanceRefresh()
    {
        if (exiting || !ui.IsHandleCreated) return;
        try { ui.BeginInvoke((MethodInvoker)ApplyAppearance); }
        catch (InvalidOperationException) { }
    }

    void ApplyAppearance()
    {
        if (exiting) return;
        bool dark = Ui.UsesDark(Config.Appearance);
        if (Ui.Dark == dark) return;
        Ui.Dark = dark;
        Ui.StyleMenu(menu);
        if (window == null || window.IsDisposed) return;

        var old = window;
        var bounds = old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds;
        var state = old.WindowState;
        bool visible = old.Visible;
        string page = old.CurrentPageName;
        old.Quit();
        if (!visible) { window = null; return; }
        MakeWindow();
        window.StartPosition = FormStartPosition.Manual;
        window.Bounds = bounds;
        window.ShowTabNamed(page);
        window.WindowState = state;
        window.Show();
    }

    void OpenWindow()
    {
        if (window == null || window.IsDisposed) MakeWindow();
        else if (!window.Visible) window.Reopen();
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    // A newer version is mentioned once, by a note - unless the window is open, where the banner
    // says it. Nothing is downloaded until you press Update.
    void Announce()
    {
        if (Config.Paused || !Updater.UpdateWaiting || Updater.Latest == announced) return;
        announced = Updater.Latest;
        if (window != null && !window.IsDisposed && window.Visible) return;
        note.Say("LinkPilot " + Updater.Latest + " is available", "Open LinkPilot to update", null);
    }

    // The first time the window is closed, a note says LinkPilot is still running and where -
    // otherwise it can look as if it has gone.
    void SayWhereItIs()
    {
        if (Config.Paused || Config.ClosedOnce) return;
        Config.ClosedOnce = true;
        Config.Save();
        using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            note.Say("LinkPilot keeps running", "Its icon is next to the clock (under ^ if hidden) - click it to open the window again", icon);
    }

    void SwitchTo(Category c)
    {
        if (Config.Paused || c == null || c.Exe.Length == 0) return;
        bool already = string.Equals(Config.Active, c.Name, StringComparison.OrdinalIgnoreCase);
        Config.Active = c.Name;
        Config.Save();
        if (window != null && !window.IsDisposed) window.Reload();
        Refresh();
        // nothing changed, but a key was pressed or an icon clicked: still confirm it
        if (already) using (var icon = IconFor(c)) note.Say("Links already open in:  " + c.Name, c.Shows, icon);
    }

    static string RulesShape() { return Config.RulesOn ? "on" : "off"; }

    // The rules switch: from its shortcut and the dock menu. The window flips Config.RulesOn itself;
    // either way Refresh() shows the note.
    void ToggleRules()
    {
        Config.RulesOn = !Config.RulesOn;
        Config.Save();
        if (window != null && !window.IsDisposed) window.Reload();
        Refresh();
    }

    void TogglePause()
    {
        Config.Paused = !Config.Paused;
        Config.Save();
        if (window != null && !window.IsDisposed) window.Reload();
        Refresh();
    }

    static string RulesCount()
    {
        int n = Config.Rules.Count(r => r.On);
        return n == 0 ? "no rules ticked yet" : n == 1 ? "1 rule in use" : n + " rules in use";
    }

    // ---- keyboard shortcuts ---------------------------------------------------------------------

    string KeysShape()
    {
        return (Config.Paused ? "paused" : Config.ShortcutsOn ? "on" : "off") + "|" + (Config.NextOn ? Config.NextKey : "") + "|" +
               (Config.PrevOn ? Config.PrevKey : "") + "|" + (Config.RulesKeyOn ? Config.RulesKey : "") + "|" +
               string.Join("|", Config.Categories.Select(c => c.Name + "=" + (c.KeyOn ? c.HotKey : "")));
    }

    // Takes the shortcuts from Windows - only while they are turned on, and not while the Shortcuts
    // window is recording a new one (pressing it would switch instead of being recorded).
    void RegisterKeys()
    {
        nextRetry.Stop();
        keys.Clear();
        keyTargets.Clear();
        nextRegistered = false;
        if (!string.Equals(lastNextKey, Config.NextKey, StringComparison.OrdinalIgnoreCase))
        {
            lastNextKey = Config.NextKey;
            lastNextPress = null;
        }
        keysShape = KeysShape();
        if (Config.Paused || !Config.ShortcutsOn || keysPaused) return;
        if (Config.NextOn && Config.NextKey.Length > 0) RegisterNext();
        if (Config.PrevOn && Config.PrevKey.Length > 0) keys.Add(2, Config.PrevKey);
        if (Config.RulesKeyOn && Config.RulesKey.Length > 0) keys.Add(3, Config.RulesKey);
        int id = 100;
        foreach (var c in Config.Categories)
        {
            if (c.KeyOn && c.HotKey.Length > 0 && keys.Add(id, c.HotKey)) keyTargets[id] = c.Name;
            id++;
        }
    }

    void RegisterNext()
    {
        if (nextRegistered || Config.Paused || !Config.ShortcutsOn || !Config.NextOn || keysPaused)
        {
            nextRetry.Stop();
            return;
        }
        nextRegistered = keys.Add(1, Config.NextKey);
        if (nextRegistered) nextRetry.Stop();
        else nextRetry.Start();
    }

    void PauseKeys(bool pause)
    {
        if (exiting) return;
        keysPaused = pause;
        RegisterKeys();
    }

    void Pressed(int id)
    {
        if (Config.Paused) return;
        if (id == 1) { lastNextPress = DateTime.Now; Step(1); }
        else if (id == 2) Step(-1);
        else if (id == 3) ToggleRules();
        else { string name; if (keyTargets.TryGetValue(id, out name)) SwitchTo(Find(name)); }
    }

    // Next or previous among the categories ticked for it (and with a browser), wrapping round. It
    // moves on from wherever the live one sits - even when the live one is not ticked itself, so a
    // category reached by its own key never traps you.
    //
    // In list order, or with the smart queue (on to begin with) by recent use, like Alt+Tab: Next
    // goes to the category live before this one, so a single press flips back, and Previous to the
    // one live longest ago. Presses in quick succession - each within RunGap of the last, with
    // nothing else changing the live category in between - are one run: they walk on along the
    // queue as it was when the run began, instead of flipping between the same two. After a run the
    // one it ended on comes first and the rest keep their order: walking A, B, C leaves C, A, B.
    void Step(int by)
    {
        var order = Config.Categories;
        if (Config.SmartQueue)
        {
            bool going = run != null && DateTime.Now - runAt < RunGap &&
                         string.Equals(Config.Active, runLanded, StringComparison.OrdinalIgnoreCase);
            if (!going) run = Queue(Config.Categories, Config.Recent, Config.Active).Select(x => x.Name).ToList();
            order = Queue(Config.Categories, run, "");
        }
        var c = StepFrom(order, Config.Active, by);
        if (c == null) { note.Say("Nothing to step through", "Tick categories for next / previous under Shortcuts…", null); return; }
        if (Config.SmartQueue)
        {
            Config.Recent = order.Select(x => x.Name).ToList();
            Config.Recent.Remove(c.Name);
            Config.Recent.Insert(0, c.Name);
            runAt = DateTime.Now;
            runLanded = c.Name;
        }
        SwitchTo(c);
    }

    // a pause longer than this ends a run of next / previous presses
    static readonly TimeSpan RunGap = TimeSpan.FromSeconds(3);
    List<string> run;          // the queue when the current run began, the live one first
    DateTime runAt;            // the last press in it
    string runLanded;          // where that press went

    // The categories in smart-queue order: the live one first, then the others by how recently they
    // were live, then any never live yet in list order. StepFrom then walks it like the list.
    public static List<Category> Queue(List<Category> all, List<string> recent, string active)
    {
        return all.OrderBy(c => string.Equals(c.Name, active, StringComparison.OrdinalIgnoreCase) ? -1 : RecentIndex(recent, c.Name)).ToList();
    }

    static int RecentIndex(List<string> recent, string name)
    {
        int i = recent.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? int.MaxValue : i;
    }

    public static Category StepFrom(List<Category> all, string active, int by)
    {
        int n = all.Count;
        int at = all.FindIndex(c => string.Equals(c.Name, active, StringComparison.OrdinalIgnoreCase));
        for (int i = 1; i <= n; i++)
        {
            int j = at < 0 ? (by > 0 ? i - 1 : n - i) : ((at + by * i) % n + n) % n;
            if (all[j].InCycle && all[j].Works()) return all[j];
        }
        return null;
    }

    void FileChanged()
    {
        string text;
        try { text = File.ReadAllText(Config.File_); } catch { return; }   // mid-write: another event follows
        if (text == Config.LastText) return;                                 // what this program wrote itself
        if (!Config.Load()) return;
        RequestAppearanceRefresh();
        if (window != null && !window.IsDisposed) window.Reload();
        Refresh();
    }

    // Config in memory is current: bring the dock up to date, and if the live category changed, say so.
    void Refresh()
    {
        if (Shape() != pinnedShape) Pin();
        if (KeysShape() != keysShape) RegisterKeys();
        Tips();
        bool activeChanged = !string.Equals(Config.Active, lastActive, StringComparison.OrdinalIgnoreCase);
        bool rulesChanged = RulesShape() != lastRules;
        lastActive = Config.Active;
        lastRules = RulesShape();
        if (Config.Paused) { note.Hide(); return; }
        FileIcon.Update();     // .htm / .html files show the browser they now open in
        if (!activeChanged && !rulesChanged) return;
        var live = Config.Current();
        string where = live != null ? live.Name : "your original browser";
        if (rulesChanged && !activeChanged)
            using (var icon = live != null ? IconFor(live) : null)
                note.Say(Config.RulesOn ? "Rules on" : "Rules off",
                         Config.RulesOn ? RulesCount() + " - other links open in " + where : "Every link opens in " + where, icon);
        else if (live != null) using (var icon = IconFor(live))
            note.Say("Links now open in:  " + live.Name, live.Shows, icon);
        else note.Say("No category is live", "Links open in your original browser" + (rulesChanged && !Config.RulesOn ? " - rules off" : ""), null);
    }

    string Shape()
    {
        return Config.Paused ? "" : string.Join("\n", Config.Categories.Where(c => c.InDock).Select(c => c.Name + "|" + c.Exe + "|" + c.Icon));
    }

    void Pin()
    {
        foreach (var n in pinned) { n.Visible = false; n.Dispose(); }
        foreach (var i in pinnedIcons) i.Dispose();
        pinned.Clear(); pinnedIcons.Clear();
        foreach (var c in Config.Categories.Where(x => x.InDock && !Config.Paused))
        {
            string name = c.Name;
            var icon = IconFor(c);
            pinnedIcons.Add(icon);
            var n = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Tag = name, Visible = true };
            n.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) SwitchTo(Find(name)); };
            pinned.Add(n);
        }
        pinnedShape = Shape();
    }

    void Tips()
    {
        var live = Config.Current();
        main.Text = Config.Paused ? "LinkPilot - paused" : Cut("LinkPilot - " + (live != null ? "links open in " + live.Name : "no category live") +
                        (!Config.RulesOn ? ", rules off" : ""));
        foreach (var n in pinned)
        {
            var c = Find((string)n.Tag);
            if (c != null) n.Text = TipFor(c);
        }
    }

    // What a pinned icon says under the mouse - set from its right-click menu.
    public static string TipFor(Category c)
    {
        return Cut(Config.TipSwitchTo ? "Switch to " + c.Name : c.Name);
    }

    void SetTips(bool switchTo)
    {
        Config.TipSwitchTo = switchTo;
        Config.Save();
        Tips();
    }

    static string Cut(string s) { return s.Length <= 63 ? s : s.Substring(0, 62) + "…"; }   // Windows' limit

    static Category Find(string name)
    {
        return Config.Categories.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    void FillMenu()
    {
        menu.Items.Clear();
        menu.Items.Add(Config.Paused ? "Resume LinkPilot" : "Pause LinkPilot", null, (s, e) => TogglePause());
        menu.Items.Add(new ToolStripSeparator());
        if (!Config.Paused) FillActiveMenu();
        menu.Items.Add("Link log…", null, (s, e) => { OpenWindow(); window.ShowTabNamed("Link log"); });
        menu.Items.Add("Open LinkPilot", null, (s, e) => OpenWindow());
        menu.Items.Add("Exit", null, (s, e) => Exit());
    }

    void FillActiveMenu()
    {
        if (Updater.UpdateWaiting)
        {
            var update = new ToolStripMenuItem("Update to " + Updater.Latest + "…") { Font = new Font(menu.Font, FontStyle.Bold) };
            update.Click += (s, e) => { OpenWindow(); window.ShowTabNamed("About"); };
            menu.Items.Add(update);
            menu.Items.Add(new ToolStripSeparator());
        }
        foreach (var c in Config.Categories)
        {
            string name = c.Name;
            var item = new ToolStripMenuItem(c.Name + (c.Shows.Length > 0 ? "     " + c.Shows : ""))
            {
                Checked = string.Equals(c.Name, Config.Active, StringComparison.OrdinalIgnoreCase),
                Enabled = c.Exe.Length > 0,
                ShortcutKeyDisplayString = Config.ShortcutsOn && c.KeyOn ? c.HotKey : ""
            };
            item.Click += (s, e) => SwitchTo(Find(name));
            menu.Items.Add(item);
        }
        if (Config.Categories.Count > 0) menu.Items.Add(new ToolStripSeparator());
        if (Config.Categories.Any(c => c.InCycle && c.Works()))
            menu.Items.Add("Next browser", null, (s, e) => Step(1));
        if (Config.ShortcutsOn && Config.NextOn && Config.NextKey.Length > 0)
        {
            string status = keysPaused ? "editing shortcuts" : !nextRegistered ? "Windows did not register the key" :
                            lastNextPress.HasValue ? "last received at " + lastNextPress.Value.ToString("HH:mm:ss") : "waiting for first press";
            menu.Items.Add(new ToolStripLabel("Next shortcut: " + status));
        }
        // rules: one click off, one click on
        var rules = new ToolStripMenuItem("Use rules  (" + RulesCount() + ")")
        {
            Checked = Config.RulesOn,
            ShortcutKeyDisplayString = Config.ShortcutsOn && Config.RulesKeyOn ? Config.RulesKey : ""
        };
        rules.Click += (s, e) => ToggleRules();
        menu.Items.Add(rules);
        // what web page files look like in File Explorer
        var looks = new ToolStripMenuItem("Icon of .htm / .html files");
        foreach (string style in new[] { "page", "browser", "own" })
        {
            string pick = style;
            var item = new ToolStripMenuItem(FileIcon.Describe(style)) { Checked = Config.FileIconStyle == style };
            item.Click += (s, e) => { Config.FileIconStyle = pick; Config.Save(); FileIcon.Update(); };
            looks.DropDownItems.Add(item);
        }
        menu.Items.Add(looks);
        var example = Config.Categories.FirstOrDefault(c => c.InDock);
        if (example != null)
        {
            var tips = new ToolStripMenuItem("Hover text on dock icons");
            var justName = new ToolStripMenuItem(example.Name) { Checked = !Config.TipSwitchTo };
            var switchTo = new ToolStripMenuItem("Switch to " + example.Name) { Checked = Config.TipSwitchTo };
            justName.Click += (s, e) => SetTips(false);
            switchTo.Click += (s, e) => SetTips(true);
            tips.DropDownItems.Add(justName);
            tips.DropDownItems.Add(switchTo);
            menu.Items.Add(tips);
        }
    }

    bool exiting;   // the menu, the Setup's signal and an update can all ask - once is enough

    void Exit()
    {
        if (exiting) return;
        exiting = true;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= SystemAppearanceChanged;
        updateClock.Stop();
        nextRetry.Dispose();
        watcher.EnableRaisingEvents = false;
        if (window != null && !window.IsDisposed) window.Quit();
        main.Visible = false; main.Dispose();
        mainIcon.Dispose();
        foreach (var n in pinned) { n.Visible = false; n.Dispose(); }
        foreach (var i in pinnedIcons) i.Dispose();
        keys.Dispose();
        copied.Dispose();
        note.Close();
        ExitThread();
    }

    // ---- icons for pinned categories ------------------------------------------------------------

    // The browser's own icon, the browser's icon recoloured, a colour with the category's first
    // letter, or an image file you picked. Anything that fails to load becomes a grey letter rather
    // than no icon at all.
    public static Icon IconFor(Category c)
    {
        string spec = c.Icon ?? "";
        try
        {
            if (spec.StartsWith("color:", StringComparison.OrdinalIgnoreCase))
                return Letter(c.Name, ColorTranslator.FromHtml(spec.Substring(6)));
            if (spec.StartsWith("tint:", StringComparison.OrdinalIgnoreCase) && (c.IsAsk || c.Exe.Length > 0 && File.Exists(c.Exe)))
            {
                int[] v = spec.Substring(5).Split(',').Select(x => int.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                using (var own = BrowserIcon(c))
                using (var src = own.ToBitmap())
                using (var tinted = Recolour(src, v[0], v[1], v[2]))
                    return Owned(tinted);
            }
            if (spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return FromFile(spec.Substring(5));
            if (c.IsAsk || c.Exe.Length > 0 && File.Exists(c.Exe))
                return BrowserIcon(c);
        }
        catch { }
        return Letter(c.Name, Color.Gray);
    }

    // The browser's icon as that profile shows it: for Brave, Chrome and Edge the one with the
    // profile's picture on it, which the browser keeps in the profile's folder; otherwise the plain
    // icon from the exe (Firefox has no per-profile icons). Ask every time has LinkPilot's own.
    internal static Icon BrowserIcon(Category c)   // also the Rules tab's
    {
        if (c.IsAsk) return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        string own = Machine.ProfileIcon(c.Exe, c.Args);
        if (own != null) try { return new Icon(own, 32, 32); } catch { }
        return Icon.ExtractAssociatedIcon(c.Exe);
    }

    static Icon FromFile(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".ico") return new Icon(path, 32, 32);
        if (ext == ".exe") return Icon.ExtractAssociatedIcon(path);
        using (var img = Image.FromFile(path))
        using (var bmp = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, 0, 0, 32, 32);
            }
            return Owned(bmp);
        }
    }

    static Icon Letter(string name, Color color)
    {
        using (var bmp = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(bmp))
            using (var fill = new SolidBrush(color))
            using (var font = new Font("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush((color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 160 ? Color.Black : Color.White))
            using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.FillEllipse(fill, 1, 1, 30, 30);
                string letter = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
                g.DrawString(letter, font, ink, new RectangleF(0, 1, 32, 32), centre);
            }
            return Owned(bmp);
        }
    }

    // The same picture with its colours moved round the colour wheel (hue, in degrees), made
    // greyer or more vivid (strength, in percent: 100 = as it was), and darker or lighter
    // (brightness, -50 to +50). Transparency is kept, so the shape stays the browser's own.
    public static Bitmap Recolour(Bitmap src, int hue, int strength, int brightness)
    {
        var bmp = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
            {
                Color p = src.GetPixel(x, y);
                if (p.A == 0) continue;
                double h = (p.GetHue() + hue + 360) % 360;
                double s = Math.Min(1.0, p.GetSaturation() * strength / 100.0);
                double l = Math.Max(0.0, Math.Min(1.0, p.GetBrightness() + brightness / 100.0));
                bmp.SetPixel(x, y, FromHsl(p.A, h, s, l));
            }
        return bmp;
    }

    static Color FromHsl(int alpha, double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, hp = h / 60.0, x = c * (1 - Math.Abs(hp % 2 - 1)), m = l - c / 2;
        double r = 0, g = 0, b = 0;
        if (hp < 1) { r = c; g = x; } else if (hp < 2) { r = x; g = c; } else if (hp < 3) { g = c; b = x; }
        else if (hp < 4) { g = x; b = c; } else if (hp < 5) { r = x; b = c; } else { r = c; b = x; }
        return Color.FromArgb(alpha, Byte(r + m), Byte(g + m), Byte(b + m));
    }

    static int Byte(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }

    // An Icon that owns its own copy of the picture, so the temporary handle can go at once.
    static Icon Owned(Bitmap bmp)
    {
        IntPtr h = bmp.GetHicon();
        try { using (var temp = Icon.FromHandle(h)) return (Icon)temp.Clone(); }
        finally { DestroyIcon(h); }
    }
}

// The short message on screen after a switch. It never takes the keyboard focus, has no taskbar
// button, lets clicks pass straight through, and fades by itself - it must not get in the way.
//
// It is drawn as one picture - a dark rounded box whose edges fade smoothly into see-through - and
// handed to Windows pixel for pixel (a "layered" window). The first version cut its corners with a
// hard-edged mask instead, which left jagged light pixels round the rim.
class Note : Form
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int CX, CY; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT dst, ref SIZE size,
        IntPtr hdcSrc, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage,
        out IntPtr bits, IntPtr section, uint offset);

    readonly Font titleFont = new Font("Segoe UI", 10F, FontStyle.Bold);
    readonly Font detailFont = new Font("Segoe UI", 9F);
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 40 };
    Bitmap picture;   // exactly what is on screen
    int wait;         // ticks left before it starts to fade
    int alpha;        // 255 = fully there, 0 = gone

    public Note()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        clock.Tick += delegate
        {
            if (--wait > 0) return;
            alpha -= 20;
            if (alpha > 0) { Push(); return; }
            clock.Stop();
            Hide();
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            clock.Dispose();
            titleFont.Dispose();
            detailFont.Dispose();
            if (picture != null) picture.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000   // layered: shown as a picture with its own see-through edges
                        | 0x08000000   // never activated: focus stays where it was
                        | 0x00000080   // tool window: no taskbar button, not in Alt+Tab
                        | 0x00000020;  // clicks pass through to whatever is underneath
            return cp;
        }
    }

    // icon: shown in front of the second line - the category's dock icon - or null for none
    public void Say(string head, string more, Icon icon)
    {
        Lay(head, more, icon);
        alpha = 255;
        wait = 45;   // 45 x 40 ms = about 1.8 seconds, then it fades
        if (!IsHandleCreated) CreateHandle();
        Push();
        if (!Visible) Show();
        clock.Stop();
        clock.Start();
    }

    // Draw it for this text and place it, without showing it - the tests look at Picture.
    // Whether there is a second line is decided from the text itself: asking a control inside a
    // window not yet on screen whether it is visible always says no, which once cut that line off.
    internal void Lay(string head, string more, Icon icon)
    {
        more = more ?? "";
        bool two = more.Length > 0;
        const int iconSize = 16;
        int indent = two && icon != null ? iconSize + 6 : 0;   // the second line starts after the icon
        SizeF t, d = SizeF.Empty;
        using (var probe = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(probe))
        {
            t = g.MeasureString(head, titleFont);
            if (two) d = g.MeasureString(more, detailFont);
        }
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        const int padding = 10;
        int maxWidth = Math.Min(360, area.Width - 2 * padding);
        int w = Math.Min(maxWidth, Math.Max(112, (int)Math.Ceiling(Math.Max(t.Width, indent + d.Width)) + 2 * padding));
        float detailHeight = two ? Math.Max(d.Height, icon == null ? 0 : iconSize) : 0;
        int h = Math.Max(36, (int)Math.Ceiling(14 + t.Height + detailHeight));

        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var path = new GraphicsPath())
        using (var fill = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window : Ui.Raised))
        using (var ink = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : Ui.Ink))
        using (var grey = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : Ui.Muted))
        using (var edge = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(133, 139, 146)))
        using (var line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
                                             FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float r = 16, i = edge.Width / 2;   // TrivioFlow's 8 px card radius
            path.AddArc(i, i, r, r, 180, 90);
            path.AddArc(w - r - i, i, r, r, 270, 90);
            path.AddArc(w - r - i, h - r - i, r, r, 0, 90);
            path.AddArc(i, h - r - i, r, r, 90, 90);
            path.CloseFigure();
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
            float y = (h - t.Height - detailHeight) / 2;
            g.DrawString(head, titleFont, ink, new RectangleF(padding, y, w - 2 * padding, t.Height), line);
            if (two)
            {
                float y2 = y + t.Height;
                if (icon != null)
                    using (var small = icon.ToBitmap())
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(small, new RectangleF(padding, y2 + (detailHeight - iconSize) / 2f, iconSize, iconSize));
                    }
                g.DrawString(more, detailFont, grey, new RectangleF(padding + indent, y2, w - 2 * padding - indent, detailHeight), line);
            }
        }
        if (picture != null) picture.Dispose();
        picture = bmp;

        Bounds = new Rectangle(area.Left + 16, area.Bottom - h - 16, w, h);
    }

    internal Bitmap Picture { get { return picture; } }

    // Hands the picture to Windows at the current fade. The pixels are copied as they are -
    // "premultiplied", the form a see-through edge must be in, or it shows up too light.
    void Push()
    {
        if (picture == null) return;
        int w = picture.Width, h = picture.Height;
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bits;
        var info = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr dib = CreateDIBSection(screen, ref info, 0, out bits, IntPtr.Zero, 0);
        var data = picture.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        var row = new byte[w * 4];
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
            Marshal.Copy(row, 0, bits + y * w * 4, row.Length);
        }
        picture.UnlockBits(data);
        IntPtr old = SelectObject(mem, dib);
        try
        {
            var at = new POINT { X = Left, Y = Top };
            var size = new SIZE { CX = w, CY = h };
            var from = new POINT();
            var blend = new BLENDFUNCTION { SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, alpha)), AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screen, ref at, ref size, mem, ref from, 0, ref blend, 2);   // ULW_ALPHA
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(dib);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
