// The main LinkPilot window. The sidebar opens the settings pages and Profiles shows
// where new links go and which browser profile each category uses. Setup uses the same window.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class SwitchForm : Form
{
    List<Browser> browsers = Machine.Browsers();
    Label header, caption, browserDetail;
    Button pause;
    PictureBox headerIcon;
    ListBox categoryList;
    BrowserTree browserTree;
    Button activate, assign, rename, remove, iconButton;
    FlowLayoutPanel categoryActions, dockActions;
    readonly Dictionary<Panel, RadioButton> navigation = new Dictionary<Panel, RadioButton>();
    Panel pageHost, selectedPage;
    Panel[] pages;
    readonly ImageList treeIcons = new ImageList { ImageSize = new Size(20, 20), ColorDepth = ColorDepth.Depth32Bit };
    Panel categoriesPage, rulesPage, shortcutsPage, cleaningPage, logPage, statisticsPage, settingsPage, aboutPage;
    SplitContainer split;
    bool keysPaused, windowActive, splitReady;
    Control warning;           // the yellow "not switched on yet" strip
    UpdateBanner banner;       // a newer version waits (Updater.cs) - not on the setup screen
    Panel noCategories;        // over the list while there are none
    CheckBox inDock;
    PictureBox iconPreview;
    bool filling;              // true while controls are being set to match the settings, not by you

    // The dock listens for this, so a change made here shows up there at once.
    public Action Saved;
    // Set by the dock: stop its shortcuts while new ones are recorded, and ask whether a
    // combination is free. Without a dock both stay null and the Shortcuts window still works.
    public Action<bool> PauseShortcuts;
    public Func<string, bool> ShortcutFree;

    public SwitchForm()
    {
        Text = "LinkPilot";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ShowInTaskbar = Config.TaskbarButton;   // a taskbar button while open, unless set to live in the dock only
        Activated += delegate
        {
            windowActive = true;
            UpdateShortcutCapture();
            CheckDefault();                       // Settings may have changed the default browser meanwhile
            if (CameBack != null) CameBack();     // the dock asks GitHub, at most every 5 minutes
        };
        Deactivate += delegate { windowActive = false; PauseKeys(false); };
        Size = new Size(960, 680);
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);

        BuildProfilesPage();
        rulesPage = Page("Rules");
        shortcutsPage = Page("Shortcuts");
        cleaningPage = Page("Link cleaning");
        logPage = Page("Link log");
        statisticsPage = Page("Statistics");
        settingsPage = Page("Settings");
        aboutPage = Page("App");
        pages = new[] { categoriesPage, rulesPage, shortcutsPage, cleaningPage, logPage, statisticsPage, settingsPage, aboutPage };
        selectedPage = categoriesPage;
        pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Surface };
        foreach (var page in pages)
        {
            page.Visible = page == selectedPage;
            pageHost.Controls.Add(page);
        }
        var sidebar = Sidebar();

        FormClosed += delegate { PauseKeys(false); };
        // Closing it only hides it: built once, it opens again at once (Reopen). It really closes only
        // when LinkPilot exits (Quit) or Windows shuts down.
        FormClosing += (s, e) =>
        {
            if (quitting || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Hide();
            PauseKeys(false);
            setupWatch.Stop();
            if (ClosedByYou != null) ClosedByYou();
        };

        warning = NotDefaultWarning();
        banner = new UpdateBanner();
        var content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Surface };
        content.Controls.Add(pageHost);
        content.Controls.Add(banner);
        content.Controls.Add(warning);
        var workspace = new Panel { Dock = DockStyle.Fill };
        workspace.Controls.Add(content);
        workspace.Controls.Add(sidebar);
        Controls.Add(workspace);
        mainScreen.Add(workspace);

        Ui.HandCursors(this);
        FillBrowsers();
        Reload();
        if (!Config.Paused && !Config.SetupDone) ShowSetup();
        // the update banner follows the updater, and the window and the setup screen coming and going
        Action updated = ShowBanner;
        Updater.Changed += updated;
        Disposed += delegate { Updater.Changed -= updated; };
        VisibleChanged += delegate { ShowBanner(); };
    }

    public Action ClosedByYou;   // the dock says where LinkPilot keeps running, the first time
    public Action CameBack;      // the window was shown or came to the front
    public Action AppearanceChanged;
    public string CurrentPageName { get { return selectedPage.Text; } }
    bool quitting;

    public void Quit() { quitting = true; Close(); }

    // Prepare the shell without building the other pages before anyone opens them.
    public void Prepare()
    {
        var handle = Handle;
    }

    // Shown again after being hidden: brought up to date - quickly, since everything is built. The tab
    // on screen is built again only if the settings changed meanwhile; the browser list only if a
    // browser or profile came or went.
    public void Reopen()
    {
        Reload();
        // as a newly made window would: the setup screen from its start, or the main screen
        if (!Config.Paused && !Config.SetupDone) ShowSetup();
        else if (setup != null && setup.Visible) LeaveSetup();
        CheckDefault();
        ShowTab();
        BeginInvoke((MethodInvoker)RefreshBrowsers);
    }

    void RefreshBrowsers()
    {
        var now = Machine.Browsers();
        if (Shape(now) == Shape(browsers)) return;
        browsers = now;
        FillBrowsers();
        UpdateButtons();
    }

    static string Shape(List<Browser> list)
    {
        return string.Join("|", list.Select(b => b.Exe + ":" + string.Join(",", b.Profiles.Select(p => p.Name + "=" + p.Args))));
    }

    static Panel Page(string name)
    {
        return new Panel { Text = name, AccessibleName = name, Dock = DockStyle.Fill, BackColor = Ui.Surface };
    }

    Control Sidebar()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 152, BackColor = Ui.Bar };
        var brand = new Panel { Dock = DockStyle.Top, Height = 62 };
        brand.Controls.Add(new PictureBox { Image = Icon.ToBitmap(), Left = 14, Top = 18, Size = new Size(26, 26), SizeMode = PictureBoxSizeMode.Zoom });
        brand.Controls.Add(new Label { Text = "LinkPilot", Left = 48, Top = 18, Height = 27, Width = 92,
                                       Font = new Font(Font.FontFamily, 13F, FontStyle.Bold), ForeColor = Ui.Ink });

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8, 0, 8, 8) };
        for (int i = pages.Length - 1; i >= 0; i--)
        {
            var page = pages[i];
            var button = new RadioButton { Appearance = Appearance.Button, Dock = DockStyle.Top, Height = 34, TabIndex = i,
                                           Text = page.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0),
                                           BackColor = Ui.Bar, ForeColor = Ui.Ink, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                                           Checked = page == selectedPage };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.CheckedBackColor = Ui.Picked;
            button.FlatAppearance.MouseOverBackColor = Ui.Soft;
            button.FlatAppearance.MouseDownBackColor = Ui.Picked;
            button.CheckedChanged += delegate { if (button.Checked) SelectPage(page); };
            navigation.Add(page, button);
            scroll.Controls.Add(button);
            if (page == settingsPage)
                scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Ui.Bar });
        }

        sidebar.Controls.Add(scroll);
        sidebar.Controls.Add(brand);
        sidebar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 1, BackColor = Ui.Line });
        return sidebar;
    }

    void BuildProfilesPage()
    {
        categoriesPage = Page("Profiles");
        categoriesPage.Padding = new Padding(16, 8, 16, 16);
        split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 12, TabStop = false };

        categoryList = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false,
                                     DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50, AccessibleName = "Categories" };
        categoryList.DrawItem += DrawRow;
        categoryList.SelectedIndexChanged += delegate { UpdateButtons(); };
        categoryList.DoubleClick += delegate { SwitchTo(Selected(), true); };
        categoryList.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            SwitchTo(Selected(), false);
            e.SuppressKeyPress = true;
        };

        noCategories = Ui.Empty("No categories yet", "Add a category to choose a browser profile.");
        noCategories.Dock = DockStyle.Fill;
        var categories = new Panel { Dock = DockStyle.Fill };
        categories.Controls.Add(categoryList);
        categories.Controls.Add(noCategories);

        var add = ProfileButton("New category", delegate { NewCategory(); });
        activate = Ui.Primary("Set active", true);
        activate.Click += delegate { SwitchTo(Selected(), false); };
        rename = ProfileButton("Rename", delegate { RenameCategory(); });
        remove = ProfileButton("Delete", delegate { DeleteCategory(); });
        categoryActions = ProfileActions(activate, rename, remove);

        inDock = new CheckBox { Text = "Show in dock", AutoSize = true, Margin = new Padding(4, 8, 3, 0) };
        inDock.CheckedChanged += delegate { if (!filling) SetInDock(inDock.Checked); };
        iconButton = ProfileButton("Dock icon…", delegate { PickIcon(); });
        iconPreview = new PictureBox { Size = new Size(20, 20), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(4, 6, 0, 0) };
        dockActions = ProfileActions(inDock, iconButton, iconPreview);
        split.Panel1.Controls.Add(ProfilePanel("Categories", add, categories, categoryActions, dockActions));

        browserTree = new BrowserTree { Dock = DockStyle.Fill, HideSelection = false, ShowLines = false, FullRowSelect = true,
                                        ItemHeight = 30, Indent = 24, ImageList = treeIcons, BorderStyle = BorderStyle.None,
                                        AccessibleName = "Browsers and profiles" };
        browserTree.AfterSelect += delegate { UpdateButtons(); };
        browserTree.DoubleClick += delegate { Assign(); };
        browserTree.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            Assign();
            e.SuppressKeyPress = true;
        };
        assign = Ui.Primary("Assign profile", true);
        assign.Click += delegate { Assign(); };
        split.Panel2.Controls.Add(ProfilePanel("Browsers & profiles", null, browserTree, ProfileActions(assign)));

        var help = new TabHelp("Profiles",
            "# Categories",
            "Choose a category and select Set active, or double-click it to switch and close the window.",
            "Select a browser profile on the right, then Assign profile to use it for the selected category.",
            "# Show in dock",
            "Pin a category next to the clock for one-click switching. Dock icon… changes that icon.",
            "# Ask every time",
            "Assign Ask every time to choose a browser for each link sent to that category.");
        help.Margin = new Padding(6, 6, 0, 0);
        var heading = new Panel { Dock = DockStyle.Top, Height = 40 };
        heading.Controls.Add(Ui.Heading("Profiles", help, 16F));
        var summary = new Panel { Dock = DockStyle.Top, Height = 92, Padding = new Padding(0, 0, 0, 12) };
        summary.Controls.Add(Header());
        categoriesPage.Controls.Add(split);
        categoriesPage.Controls.Add(summary);
        categoriesPage.Controls.Add(heading);

        // Setup can leave the Profiles page hidden on first opening. Wait until it has room.
        split.SizeChanged += delegate
        {
            if (splitReady || split.Width < 440) return;
            splitReady = true;
            split.SplitterDistance = (split.Width - split.SplitterWidth) / 2;
            split.Panel1MinSize = 205;
            split.Panel2MinSize = 205;
        };
    }

    static Button ProfileButton(string text, EventHandler click)
    {
        var button = Ui.Button(text, click);
        button.MinimumSize = new Size(56, Ui.ButtonHeight);
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Padding = new Padding(4, 0, 4, 0);
        return button;
    }

    static FlowLayoutPanel ProfileActions(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                       WrapContents = false, Padding = new Padding(0, 4, 0, 1), BackColor = Ui.Bar };
        row.Controls.AddRange(controls);
        return row;
    }

    static Control ProfilePanel(string title, Button action, Control body, params Control[] footers)
    {
        var card = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = Ui.Bar };
        card.Paint += (s, e) => ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, Ui.LineStrong, ButtonBorderStyle.Solid);
        var heading = new Panel { Dock = DockStyle.Top, Height = 35, BackColor = Ui.Bar };
        var label = new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold), ForeColor = Ui.Ink };
        heading.Controls.Add(label);
        if (action != null)
        {
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            right.Controls.Add(action);
            heading.Controls.Add(right);
        }
        card.Controls.Add(body);
        card.Controls.Add(heading);
        foreach (var footer in footers) card.Controls.Add(footer);
        return card;
    }

    // Where links go right now, with the control to pause or resume routing.
    Control Header()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Ui.HelpBack, Padding = new Padding(12, 8, 12, 8) };
        headerIcon = new PictureBox { Dock = DockStyle.Fill, Margin = new Padding(4, 12, 12, 10), SizeMode = PictureBoxSizeMode.Zoom };
        caption = new Label { Dock = DockStyle.Top, Height = 18, AutoEllipsis = true, ForeColor = Ui.Muted };
        header = new Label { Dock = DockStyle.Top, Height = 26, AutoEllipsis = true, ForeColor = Ui.Ink,
                             Font = new Font(Font.FontFamily, 14F, FontStyle.Bold) };
        browserDetail = new Label { Dock = DockStyle.Top, Height = 18, AutoEllipsis = true, ForeColor = Ui.Muted };
        pause = Ui.Button("Pause LinkPilot", delegate
        {
            Config.Paused = !Config.Paused;
            Save();
            Reload();
        });
        pause.Anchor = AnchorStyles.Right;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var status = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        status.Controls.Add(browserDetail);
        status.Controls.Add(header);
        status.Controls.Add(caption);
        layout.Controls.Add(headerIcon, 0, 0);
        layout.Controls.Add(status, 1, 0);
        layout.Controls.Add(pause, 2, 0);
        panel.Controls.Add(layout);
        return panel;
    }

    // Everything in this window is ignored by Windows until LinkPilot is the default browser,
    // and that has to be set by hand in Settings. Without saying so, the whole thing just looks
    // broken: you set up categories, click a link somewhere, and it opens in the old browser.
    public bool IsDefaultBrowser
    {
        get
        {
            // Windows 11 24H2 and later record the choice in UserChoiceLatest and leave the older
            // UserChoice as it was - on this PC it still said Firefox after LinkPilot had been
            // chosen in Settings. So the newer record wins whenever it exists.
            const string https = @"SOFTWARE\Microsoft\Windows\Shell\Associations\UrlAssociations\https\";
            try
            {
                string id = ProgIdAt(https + @"UserChoiceLatest\ProgId") ?? ProgIdAt(https + "UserChoice");
                return id != null && id.StartsWith("BrowserSwitch", StringComparison.OrdinalIgnoreCase);
            }
            catch { return true; }   // cannot tell: say nothing rather than nag wrongly
        }
    }

    static string ProgIdAt(string key)
    {
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))
            return k == null ? null : k.GetValue("ProgId") as string;
    }

    // The default browser now - its name, as Windows lists it, and its program - or null. Found
    // through the browsers' registrations: the one whose https handler is the chosen one.
    static string[] CurrentDefault()
    {
        const string https = @"SOFTWARE\Microsoft\Windows\Shell\Associations\UrlAssociations\https\";
        return BrowserFor(ProgIdAt(https + @"UserChoiceLatest\ProgId") ?? ProgIdAt(https + "UserChoice"));
    }

    // The browser whose https handler is this one ("FirefoxURL-308046B0AF4A39CB"): name and program.
    static string[] BrowserFor(string id)
    {
        if (id == null) return null;
        foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            using (var clients = hive.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet"))
            {
                if (clients == null) continue;
                foreach (string name in clients.GetSubKeyNames())
                    using (var urls = clients.OpenSubKey(name + @"\Capabilities\URLAssociations"))
                    using (var client = clients.OpenSubKey(name))
                    using (var open = clients.OpenSubKey(name + @"\shell\open\command"))
                    {
                        if (urls == null || !string.Equals(urls.GetValue("https") as string, id, StringComparison.OrdinalIgnoreCase)) continue;
                        string label = (client.GetValue("") as string) ?? name;
                        string command = open == null ? null : open.GetValue("") as string;
                        string exe = command == null ? null : command.Trim().StartsWith("\"") ? command.Trim().Substring(1).Split('"')[0] : command.Split(' ')[0];
                        return new[] { label, exe != null && File.Exists(exe) ? exe : null };
                    }
            }
        return null;
    }

    // Whether LinkPilot is the default browser can change while the window is open - in
    // Settings, or by another browser asking to be the default. Checked whenever the window comes
    // to the front: the yellow strip and the top line follow.
    void CheckDefault()
    {
        ShowBanner();
        if (setup != null && setup.Visible) return;
        if (warning != null) warning.Visible = !IsDefaultBrowser;
        ShowHeader();
    }

    // The update banner: while a newer version waits, unless closed with ✕ or the setup screen shows.
    // Followed while the window is on screen; Visible says nothing about it while it is hidden.
    void ShowBanner()
    {
        if (banner == null || !Visible) return;
        banner.Visible = !Config.Paused && Updater.UpdateWaiting && !Updater.BannerClosed && !(setup != null && setup.Visible);
        if (banner.Visible) banner.Fill();
    }

    Control NotDefaultWarning()
    {
        var strip = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Ui.WarnBack, Visible = !IsDefaultBrowser };
        strip.Padding = new Padding(10, 9, 12, 9);
        var say = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Ui.Warn,
                              Font = new Font(Font, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
                              Text = "Windows opens links outside LinkPilot." };
        var open = Ui.Button("Set it up", delegate { ShowSetup(); });
        open.AutoSize = false;
        open.Dock = DockStyle.Right;
        open.Width = 170;
        strip.Controls.Add(say);
        strip.Controls.Add(open);
        return strip;
    }

    // read by --selftest, so the window can be checked without being shown
    public int CategoryCount { get { return categoryList.Items.Count; } }
    public int BrowserCount { get { return browserTree.Nodes.Cast<TreeNode>().Count(t => !IsAskNode(t)); } }
    public int ProfileCount { get { int n = 0; foreach (TreeNode t in browserTree.Nodes) if (!IsAskNode(t)) n += t.Nodes.Count; return n; } }
    static bool IsAskNode(TreeNode t) { var b = t.Tag as Browser; return b != null && b.Exe == Category.AskExe; }
    public int SwitchButtonCount { get { return activate.Visible ? 1 : 0; } }
    public string TabNames { get { return string.Join(", ", pages.Select(p => p.Text)); } }

    // Also accepts names used by the tray and earlier versions of the setup guide.
    public void ShowTabNamed(string name)
    {
        if (string.Equals(name, "Categories", StringComparison.OrdinalIgnoreCase)) name = "Profiles";
        if (name.StartsWith("About", StringComparison.OrdinalIgnoreCase)) name = "App";
        var page = pages.FirstOrDefault(p => p.Text.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        if (page == null) return;
        if (navigation[page].Checked) ShowTab();
        else navigation[page].Checked = true;
    }

    void SelectPage(Panel page)
    {
        if (selectedPage == page) return;
        var previous = selectedPage;
        pageHost.SuspendLayout();
        try
        {
            selectedPage = page;
            ShowTab();
            page.Visible = true;
            page.BringToFront();
            previous.Visible = false;
        }
        finally { pageHost.ResumeLayout(); }
    }

    // Keep an opened page until settings that its controls display have changed elsewhere.
    readonly Dictionary<Panel, string> builtFor = new Dictionary<Panel, string>();

    string PageSettings(Panel page)
    {
        string[] prefixes = page == cleaningPage ? new[] { "clean", "unwrap" }
                          : page == rulesPage ? new[] { "rule=", "rules=", "category=" }
                          : page == shortcutsPage ? new[] { "shortcuts=", "next", "previous", "default-", "smart-queue=", "rules-key", "category=" }
                          : page == settingsPage ? new[] { "appearance=", "taskbar=" }
                          : page == aboutPage ? new[] { "check-updates=" }
                          : page == logPage ? new[] { "log=" }
                          : new string[0];
        return string.Join("\n", Config.LastText.Split('\n').Where(line => prefixes.Any(prefix => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))));
    }

    void ShowTab()
    {
        UpdateShortcutCapture();
        Build(selectedPage);
        if (selectedPage == shortcutsPage)   // now that the dock has let go of its keys
            foreach (var page in shortcutsPage.Controls.OfType<ShortcutsPage>()) page.CheckAgain();
    }

    void Build(Panel page)
    {
        string was;
        if (page == categoriesPage) return;
        string settings = PageSettings(page);
        if (builtFor.TryGetValue(page, out was) && was == settings) return;
        Control content = page == rulesPage ? new RulesPage(() => { Save(); Reload(); }, () => ShowTabNamed("Categories"))
                        : page == shortcutsPage ? new ShortcutsPage(ShortcutFree, () => { Save(); Reload(); })
                        : page == cleaningPage ? new CleaningPage(Save)
                        : page == logPage ? new LogPage(Save)
                        : page == statisticsPage ? new StatisticsPage()
                        : page == settingsPage ? new SettingsPage(Save, () => { if (AppearanceChanged != null) AppearanceChanged(); })
                        : (Control)new AboutPage(Save, ShowSetup, ShowGuide);
        page.SuspendLayout();
        foreach (var old in page.Controls.Cast<Control>().ToList()) old.Dispose();
        page.Controls.Add(content);
        page.ResumeLayout();
        builtFor[page] = settings;
    }

    // Release the global shortcuts while their editor or the guide is in the foreground.
    void UpdateShortcutCapture()
    {
        PauseKeys(windowActive && (setup != null && setup.Visible ? guideStep == 6 : selectedPage == shortcutsPage));
    }

    void PauseKeys(bool pause)
    {
        if (pause == keysPaused) return;
        keysPaused = pause;
        if (PauseShortcuts != null) PauseShortcuts(pause);
    }
    public string HeaderText { get { return (caption.Text + " " + header.Text).Trim(); } }

    static Button Button_(string text, EventHandler onClick) { return Ui.Button(text, onClick); }

    // ---- filling in -----------------------------------------------------------------------------

    // Every browser with its own icon, in bold; under it its profiles, each with the profile's
    // picture where the browser keeps one (Brave, Chrome, Edge).
    void FillBrowsers()
    {
        browserTree.BeginUpdate();
        browserTree.Nodes.Clear();
        treeIcons.Images.Clear();
        using (var bold = new Font(Font, FontStyle.Bold))
        {
            foreach (var b in browsers)
            {
                string own = TreeIcon(b.Exe, null);
                var node = new TreeNode(b.Name) { Tag = b, NodeFont = new Font(bold, FontStyle.Bold), ImageKey = own, SelectedImageKey = own };
                foreach (var p in b.Profiles)
                {
                    string pic = TreeIcon(b.Exe, p.Args) ?? own;
                    var child = new TreeNode(p.Name) { Tag = new object[] { b, p }, ImageKey = pic, SelectedImageKey = pic };
                    if (p.Args.Length == 0) child.ForeColor = Ui.Muted;   // "(as it opens normally)"
                    node.Nodes.Add(child);
                }
                browserTree.Nodes.Add(node);
                node.Expand();
            }
            // not a browser: Ask every time - a category set to it asks, for each link, which of the
            // other categories to open it in (Ask.cs)
            if (browsers.Count > 0)
            {
                var ask = new Browser { Name = "Ask every time", Exe = Category.AskExe };
                ask.Profiles.Add(new Profile { Name = "(a small window asks, for each link)", Args = "" });
                using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) treeIcons.Images.Add(Category.AskExe, icon.ToBitmap());
                var node = new TreeNode(ask.Name) { Tag = ask, NodeFont = new Font(bold, FontStyle.Bold),
                                                    ImageKey = Category.AskExe, SelectedImageKey = Category.AskExe };
                node.Nodes.Add(new TreeNode(ask.Profiles[0].Name) { Tag = new object[] { ask, ask.Profiles[0] }, ForeColor = Ui.Muted,
                                                                     ImageKey = Category.AskExe, SelectedImageKey = Category.AskExe });
                browserTree.Nodes.Add(node);
                node.Expand();
            }
        }
        browserTree.EndUpdate();
        if (browsers.Count == 0)
            browserTree.Nodes.Add(new TreeNode("No browsers found - is anything installed?"));
        MarkUsedProfiles();
    }

    // The browser's icon, or the profile's own picture; its key in the list, or null if there is none.
    string TreeIcon(string exe, string args)
    {
        string file = args == null ? exe : Machine.ProfileIcon(exe, args);
        if (file == null || !File.Exists(file)) return null;
        if (treeIcons.Images.ContainsKey(file)) return file;
        try
        {
            using (var icon = file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ? new Icon(file, 32, 32) : Icon.ExtractAssociatedIcon(file))
                treeIcons.Images.Add(file, icon.ToBitmap());
            return file;
        }
        catch { return null; }
    }

    // After a profile's name: which categories use it - "Work (Profile 2)   ←  Work".
    void MarkUsedProfiles()
    {
        foreach (TreeNode b in browserTree.Nodes)
            foreach (TreeNode n in b.Nodes)
            {
                var pair = n.Tag as object[]; if (pair == null) continue;
                var br = (Browser)pair[0]; var p = (Profile)pair[1];
                var users = Config.Categories.Where(c => string.Equals(c.Exe, br.Exe, StringComparison.OrdinalIgnoreCase) && c.Args == p.Args)
                                             .Select(c => c.Name).ToList();
                string text = p.Name + (users.Count > 0 ? "     ←  " + string.Join(", ", users) : "");
                if (n.Text != text) n.Text = text;
            }
    }

    public void Reload()
    {
        if (browserTree != null) MarkUsedProfiles();
        string keep = Selected() != null ? Selected().Name : null;

        categoryList.BeginUpdate();
        foreach (Row old in categoryList.Items) old.Dispose();
        categoryList.Items.Clear();
        foreach (var c in Config.Categories)
            categoryList.Items.Add(new Row(c, string.Equals(c.Name, Config.Active, StringComparison.OrdinalIgnoreCase)));
        categoryList.EndUpdate();
        noCategories.Visible = Config.Categories.Count == 0;
        categoryList.Visible = !noCategories.Visible;

        for (int i = 0; i < categoryList.Items.Count; i++)
            if (((Row)categoryList.Items[i]).Cat.Name == keep) categoryList.SelectedIndex = i;
        if (categoryList.SelectedIndex < 0 && categoryList.Items.Count > 0)
        {
            int current = Config.Categories.FindIndex(c => string.Equals(c.Name, Config.Active, StringComparison.OrdinalIgnoreCase));
            categoryList.SelectedIndex = Math.Max(0, current);
        }

        ShowHeader();
        ShowBanner();
        int rules = Config.Rules.Count(r => r.On);
        navigation[rulesPage].Text = Config.RulesOn && rules > 0 ? "Rules (" + rules + ")" : "Rules";
        UpdateButtons();
    }

    void ShowHeader()
    {
        pause.Text = Config.Paused ? "Resume LinkPilot" : "Pause LinkPilot";
        var live = Config.Current();
        bool isDefault = IsDefaultBrowser;
        var old = headerIcon.Image;
        headerIcon.Image = null;
        if (old != null) old.Dispose();

        if (!isDefault || Config.Paused || live == null || !live.Works())
        {
            string[] browser = CurrentOrOriginalBrowser(isDefault);
            string name = browser != null ? browser[0] : "Default browser";
            caption.Text = Config.Paused ? "Routing paused" : !isDefault ? "Windows default browser" : "Links open in";
            header.Text = name;
            browserDetail.Text = Config.Paused ? "Links open unchanged" : isDefault ? "No active category with a browser" : "Links bypass LinkPilot";
            if (browser != null && !string.IsNullOrEmpty(browser[1]))
                try { using (var icon = Icon.ExtractAssociatedIcon(browser[1])) headerIcon.Image = icon.ToBitmap(); } catch { }
        }
        else
        {
            caption.Text = Config.RulesOn && Config.Rules.Any(r => r.On) ? "Links open in unless a rule matches" : "Links open in";
            header.Text = live.Name;
            browserDetail.Text = live.Shows;
            try { using (var icon = Tray.BrowserIcon(live)) headerIcon.Image = icon.ToBitmap(); } catch { }
        }
        if (headerIcon.Image == null) headerIcon.Image = Icon.ToBitmap();
    }

    static string[] CurrentOrOriginalBrowser(bool linkPilotIsDefault)
    {
        if (!linkPilotIsDefault) return CurrentDefault();
        string exe = Program.OriginalBrowserExe();
        return exe.Length == 0 ? null : new[] { Program.BrowserName(exe), exe };
    }

    // one line in the category list: its icon, its name (and LIVE), and what it opens in
    class Row : IDisposable
    {
        public readonly Category Cat; public readonly bool Live; public Bitmap Picture;
        public Row(Category c, bool isLive)
        {
            Cat = c; Live = isLive;
            try { using (var icon = c.Works() ? Tray.BrowserIcon(c) : Tray.IconFor(c)) Picture = icon.ToBitmap(); } catch { }
        }
        public string Detail
        {
            get
            {
                return (Cat.Shows.Length > 0 ? Cat.Shows : "No browser yet - pick one on the right") +
                       (Config.ShortcutsOn && Cat.KeyOn && Cat.HotKey.Length > 0 ? "  ·  " + Cat.HotKey : "") +
                       (Cat.InDock ? "  ·  in dock" : "");
            }
        }
        public override string ToString() { return (Live ? "live: " : "") + Cat.Name + " - " + Detail; }   // for screen readers
        public void Dispose() { if (Picture != null) Picture.Dispose(); }
    }

    void DrawRow(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= categoryList.Items.Count) return;
        var row = (Row)categoryList.Items[e.Index];
        var g = e.Graphics;
        var r = e.Bounds;
        bool picked = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(picked ? Ui.Picked : categoryList.BackColor)) g.FillRectangle(bg, r);
        if (row.Picture != null) g.DrawImage(row.Picture, r.Left + 10, r.Top + (r.Height - 28) / 2, 28, 28);
        int x = r.Left + 48;
        int titleRight = r.Right - 6;
        if (row.Live)
        {
            using (var small = new Font(Font.FontFamily, 7.5F, FontStyle.Bold))
            {
                int width = TextRenderer.MeasureText(g, "Active", small).Width + 6;
                var badge = new Rectangle(r.Right - width - 8, r.Top + 8, width, 16);
                var fill = Ui.Dark ? Color.FromArgb(36, 90, 51) : Color.FromArgb(194, 232, 202);
                var ink = Ui.Dark ? Color.FromArgb(198, 240, 204) : Ui.Ok;
                var previous = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var shape = new GraphicsPath())
                using (var tint = new SolidBrush(fill))
                {
                    const int diameter = 8; // TrivioFlow's 4 px chip radius.
                    shape.AddArc(badge.Left, badge.Top, diameter, diameter, 180, 90);
                    shape.AddArc(badge.Right - diameter, badge.Top, diameter, diameter, 270, 90);
                    shape.AddArc(badge.Right - diameter, badge.Bottom - diameter, diameter, diameter, 0, 90);
                    shape.AddArc(badge.Left, badge.Bottom - diameter, diameter, diameter, 90, 90);
                    shape.CloseFigure();
                    g.FillPath(tint, shape);
                }
                g.SmoothingMode = previous;
                TextRenderer.DrawText(g, "Active", small, badge, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                titleRight = badge.Left - 6;
            }
        }
        var textFlags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        using (var bold = new Font(Font, FontStyle.Bold))
            TextRenderer.DrawText(g, row.Cat.Name, bold, new Rectangle(x, r.Top + 6, Math.Max(0, titleRight - x), 19), Ui.Ink, textFlags);
        TextRenderer.DrawText(g, row.Detail, Font, new Rectangle(x, r.Top + 26, Math.Max(0, r.Right - x - 8), 18),
                              row.Cat.Exe.Length > 0 ? Ui.Muted : Ui.Warn, textFlags);
        if (e.Index < categoryList.Items.Count - 1 && !picked)
            using (var line = new Pen(Ui.Line)) g.DrawLine(line, x, r.Bottom - 1, r.Right - 8, r.Bottom - 1);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }

    Category Selected()
    {
        var row = categoryList.SelectedItem as Row;
        return row == null ? null : row.Cat;
    }

    void UpdateButtons()
    {
        var selection = Selected();
        var node = browserTree.SelectedNode;
        bool hasProfile = node != null && node.Tag is object[];
        bool hasCategory = selection != null;
        bool canSwitch = hasCategory && !Config.Paused && selection.Works() &&
                         !string.Equals(selection.Name, Config.Active, StringComparison.OrdinalIgnoreCase);
        activate.Visible = canSwitch;
        categoryActions.Visible = hasCategory;
        assign.Parent.Visible = hasCategory && hasProfile;

        // The dock controls follow the selected category.
        filling = true;
        dockActions.Visible = hasCategory && selection.Exe.Length > 0;
        inDock.Checked = hasCategory && selection.InDock;
        iconButton.Visible = iconPreview.Visible = inDock.Checked;
        var old = iconPreview.Image;
        iconPreview.Image = null;
        if (inDock.Checked) using (var icon = Tray.IconFor(selection)) iconPreview.Image = icon.ToBitmap();
        if (old != null) old.Dispose();
        filling = false;
    }

    // ---- actions ---------------------------------------------------------------------------------

    // A tab that saves shows its own change already, so it is not built again for it.
    void Save()
    {
        Config.Save();
        if (selectedPage != null && builtFor.ContainsKey(selectedPage)) builtFor[selectedPage] = PageSettings(selectedPage);
        if (Saved != null) Saved();
    }


    void SetInDock(bool on)
    {
        var c = Selected(); if (c == null) return;
        c.InDock = on;
        Save();
        Reload();
    }

    // What the selected category's dock icon shows.
    void PickIcon()
    {
        var c = Selected(); if (c == null) return;
        var pick = new ContextMenuStrip();
        pick.Items.Add("The browser's own icon (with the profile's picture, where it has one)", null,
                       delegate { c.Icon = ""; Save(); UpdateButtons(); });
        // two profiles of one browser: same shape, different colours, still recognisably that browser
        var recolour = pick.Items.Add("Recolour the browser's icon…", null, delegate
        {
            using (var ed = new IconEditor(c))
                if (ed.ShowDialog(this) == DialogResult.OK) { c.Icon = ed.Spec; Save(); UpdateButtons(); }
        });
        recolour.Enabled = c.Exe.Length > 0;
        pick.Items.Add("A colour with a letter…", null, delegate
        {
            using (var dlg = new ColorDialog { FullOpen = true })
                if (dlg.ShowDialog(this) == DialogResult.OK)
                { c.Icon = "color:" + ColorTranslator.ToHtml(Color.FromArgb(dlg.Color.R, dlg.Color.G, dlg.Color.B)); Save(); UpdateButtons(); }
        });
        pick.Items.Add("An image file…", null, delegate
        {
            using (var dlg = new OpenFileDialog { Title = "Dock icon for " + c.Name,
                       Filter = "Icons and pictures|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.exe|All files|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK) { c.Icon = "file:" + dlg.FileName; Save(); UpdateButtons(); }
        });
        pick.Show(iconButton, new Point(0, iconButton.Height));
    }

    void NewCategory()
    {
        string name = Ask("Name for the new category", "Work");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (Config.Categories.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
        { MessageBox.Show(this, "There is already a category called " + name + "."); return; }

        AddCategory(name, "", "", "");
        Save();
        Reload();
        for (int i = 0; i < categoryList.Items.Count; i++)
            if (((Row)categoryList.Items[i]).Cat.Name == name) categoryList.SelectedIndex = i;
    }

    // A new category, with the shortcut suggested for it - live if it is the only one. Not saved yet.
    // Also used by the guide.
    static Category AddCategory(string name, string exe, string args, string shows)
    {
        string key = Config.SuggestKey(name, Config.Categories.Count + 1);
        var c = new Category { Name = name, Exe = exe, Args = args, Shows = shows, HotKey = key, DefaultKey = key };
        Config.Categories.Add(c);
        if (Config.Categories.Count == 1) Config.Active = name;
        return c;
    }

    void RenameCategory()
    {
        var c = Selected(); if (c == null) return;
        string name = Ask("New name for “" + c.Name + "”", c.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        if (string.Equals(Config.Active, c.Name, StringComparison.OrdinalIgnoreCase)) Config.Active = name.Trim();
        foreach (var r in Config.Rules.Where(r => string.Equals(r.Category, c.Name, StringComparison.OrdinalIgnoreCase)))
            r.Category = name.Trim();      // rules follow the category to its new name
        for (int i = 0; i < Config.Recent.Count; i++)   // and so does its place in the smart queue
            if (string.Equals(Config.Recent[i], c.Name, StringComparison.OrdinalIgnoreCase)) Config.Recent[i] = name.Trim();
        c.Name = name.Trim();
        Save(); Reload();
    }

    void DeleteCategory()
    {
        var c = Selected(); if (c == null) return;
        if (MessageBox.Show(this, "Delete the category “" + c.Name + "”?", "LinkPilot",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Config.Categories.Remove(c);
        if (string.Equals(Config.Active, c.Name, StringComparison.OrdinalIgnoreCase))
            Config.Active = Config.Categories.Count > 0 ? Config.Categories[0].Name : "";
        Save(); Reload();
    }

    void Assign()
    {
        var c = Selected();
        var node = browserTree.SelectedNode;
        if (c == null || node == null || !(node.Tag is object[])) return;
        var pair = (object[])node.Tag;
        var b = (Browser)pair[0]; var p = (Profile)pair[1];

        c.Exe = b.Exe;
        c.Args = p.Args;
        c.Shows = p.Args.Length == 0 ? b.Name : b.Name + " — " + p.Name;
        Save();
        Reload();
    }

    void SwitchTo(Category c, bool close)
    {
        if (Config.Paused || c == null) return;
        if (!c.Works())
        { MessageBox.Show(this, "Choose an available browser profile for “" + c.Name + "” first."); return; }
        Config.Active = c.Name;
        Save();
        if (close) Close();
        else { Reload(); categoryList.Focus(); }
    }

    // A one-line prompt. WinForms has no built-in one, and pulling in Visual Basic's just for this
    // would be silly.
    string Ask(string question, string preset)
    {
        using (var dlg = new Form { Text = "LinkPilot", Size = new Size(380, 165), FormBorderStyle = FormBorderStyle.FixedDialog,
                                    StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Font = Font })
        {
            var label = new Label { Text = question, Left = 14, Top = 16, Width = 340, AutoSize = false, Height = 20 };
            var box = new TextBox { Text = preset, Left = 14, Top = 42, Width = 340 };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 190, Top = 80, Width = 78 };
            var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 276, Top = 80, Width = 78 };
            dlg.Controls.AddRange(new Control[] { label, box, ok, no });
            dlg.AcceptButton = ok; dlg.CancelButton = no;
            Ui.HandCursors(dlg);
            box.SelectAll();
            return dlg.ShowDialog(this) == DialogResult.OK ? box.Text : null;
        }
    }
}

// A small editor for a pinned category's dock icon: the browser's own icon, recoloured. Two profiles
// of the same browser - Brave for Work and Brave for Home - then look different in the dock, and
// both still look like Brave. Nothing changes until OK.
class IconEditor : Form
{
    readonly Category sample;   // a stand-in carrying the settings being tried
    readonly TrackBar hue, strength, bright;
    readonly PictureBox big = new PictureBox { Size = new Size(64, 64), SizeMode = PictureBoxSizeMode.Zoom };
    readonly PictureBox actual = new PictureBox { Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.CenterImage,
                                                  Margin = new Padding(14, 16, 3, 3) };

    public string Spec { get { return "tint:" + hue.Value + "," + strength.Value + "," + bright.Value; } }

    public IconEditor(Category c)
    {
        sample = new Category { Name = c.Name, Exe = c.Exe, Args = c.Args, Shows = c.Shows };
        int h = 0, s = 100, b = 0;
        if (c.Icon.StartsWith("tint:", StringComparison.OrdinalIgnoreCase))
            try { var v = c.Icon.Substring(5).Split(','); h = int.Parse(v[0]); s = int.Parse(v[1]); b = int.Parse(v[2]); } catch { }

        Text = "Dock icon for " + c.Name;
        Font = new Font("Segoe UI", 9F);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        var previews = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(3, 0, 3, 8) };
        previews.Controls.Add(big);
        previews.Controls.Add(actual);
        previews.Controls.Add(new Label { AutoSize = true, Margin = new Padding(12, 24, 3, 3), ForeColor = Ui.Muted,
                                          Text = "large, and at its real size" });
        table.Controls.Add(previews, 0, 0);
        table.SetColumnSpan(previews, 2);

        hue = Slider(table, 1, "Colour", -180, 180, h, 30);
        strength = Slider(table, 2, "Strength", 0, 200, s, 25);
        bright = Slider(table, 3, "Brightness", -50, 50, b, 10);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill,
                                            Margin = new Padding(0, 8, 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var reset = new Button { Text = "Reset", AutoSize = true };
        reset.Click += delegate { hue.Value = 0; strength.Value = 100; bright.Value = 0; };
        buttons.Controls.AddRange(new Control[] { cancel, ok, reset });
        table.Controls.Add(buttons, 0, 4);
        table.SetColumnSpan(buttons, 2);
        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(table);
        ShowPreview();
        Ui.HandCursors(this);
    }

    TrackBar Slider(TableLayoutPanel table, int row, string name, int min, int max, int value, int tick)
    {
        var label = new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 10, 12, 3) };
        var bar = new TrackBar { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                                 TickFrequency = tick, SmallChange = 1, LargeChange = tick, Width = 280 };
        bar.ValueChanged += delegate { ShowPreview(); };
        table.Controls.Add(label, 0, row);
        table.Controls.Add(bar, 1, row);
        return bar;
    }

    void ShowPreview()
    {
        sample.Icon = Spec;
        using (var icon = Tray.IconFor(sample))
        {
            var oldBig = big.Image;
            var oldActual = actual.Image;
            big.Image = icon.ToBitmap();
            actual.Image = icon.ToBitmap();
            if (oldBig != null) oldBig.Dispose();
            if (oldActual != null) oldActual.Dispose();
        }
    }
}

// The browser row opens or closes its profiles. Drawing the rows keeps both disclosure states
// in the same slot while the native tree still handles keyboard navigation and selection.
class BrowserTree : TreeView
{
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window, string app, string idList);

    public BrowserTree() { DrawMode = TreeViewDrawMode.OwnerDrawAll; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { SetWindowTheme(Handle, "explorer", null); } catch { }
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        var node = e.Node;
        var g = e.Graphics;
        var row = new Rectangle(0, e.Bounds.Top, ClientSize.Width, e.Bounds.Height);
        bool selected = node == SelectedNode;
        using (var surface = new SolidBrush(selected ? Ui.Picked : BackColor)) g.FillRectangle(surface, row);

        int textLeft = node.Bounds.Left;
        var images = ImageList;
        int imageWidth = images != null ? images.ImageSize.Width : 0;
        int imageLeft = textLeft - imageWidth - 3;
        if (images != null && !string.IsNullOrEmpty(node.ImageKey))
        {
            int index = images.Images.IndexOfKey(node.ImageKey);
            if (index >= 0)
                images.Draw(g, imageLeft, row.Top + (row.Height - images.ImageSize.Height) / 2, index);
        }
        if (node.Nodes.Count != 0)
            DrawChevron(g, imageLeft - 20, row.Top + (row.Height - 16) / 2, node.IsExpanded);

        var text = new Rectangle(textLeft, row.Y, Math.Max(0, row.Right - textLeft - 4), row.Height);
        TextRenderer.DrawText(g, node.Text, node.NodeFont ?? Font, text,
                              node.ForeColor.IsEmpty ? ForeColor : node.ForeColor,
                              TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                              TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
        if (selected && Focused) ControlPaint.DrawFocusRectangle(g, row, Ui.Ink, Ui.Picked);
    }

    static void DrawChevron(Graphics g, int x, int y, bool expanded)
    {
        // TrivioFlow disclosure, rotated 90 degrees about (8,8) for the open state.
        Point[] points = expanded
            ? new[] { new Point(x + 12, y + 6), new Point(x + 8, y + 10), new Point(x + 4, y + 6) }
            : new[] { new Point(x + 6, y + 4), new Point(x + 10, y + 8), new Point(x + 6, y + 12) };
        var previous = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var stroke = new Pen(Ui.Muted, 1.5F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(stroke, points);
        g.SmoothingMode = previous;
    }

    TreeNode RowAt(Point point)
    {
        var hit = HitTest(point).Node;
        if (hit != null) return hit;
        for (var node = TopNode; node != null; node = node.NextVisibleNode)
        {
            var bounds = node.Bounds;
            if (bounds.Height == 0 || point.Y < bounds.Top) break;
            if (point.Y < bounds.Bottom) return node;
        }
        return null;
    }

    // A browser's row - anywhere on it, its arrow included - opens or closes on the very press of the
    // button, handled here and not passed on. Passed on, Windows would first watch the mouse for a
    // moment to see whether a drag starts, and a quick next click could get lost in that moment:
    // every second or third click did nothing. A quick second click arrives as a double-click; on a
    // browser's row it simply counts as one more click. Profiles keep Windows' own handling: a click
    // selects one, a double-click means "use this profile".
    protected override void WndProc(ref Message m)
    {
        const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONDBLCLK = 0x0203;
        if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_LBUTTONDBLCLK)
        {
            var at = new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
            var node = RowAt(at);
            if (node != null && node.Nodes.Count != 0)
            {
                if (!Focused) Focus();
                node.Toggle();
                return;
            }
        }
        base.WndProc(ref m);
    }

    // the hand over a browser's row, since the whole row can be clicked
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var node = RowAt(e.Location);
        Cursor = node != null && node.Nodes.Count != 0 ? Cursors.Hand : Cursors.Default;
    }
}
