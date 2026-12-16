// The link log: every link LinkPilot handed on - when, from which app, where it opened and why,
// and whether it was changed on the way (a redirect skipped, tracking removed).
//
// It is kept only on this computer, in link-log.txt next to the program, one line per link, the
// newest 1000. Nothing is sent anywhere. It can be switched off, and cleared, on its tab.
//
// Each link is handed on by its own short-lived copy of the program, so two links clicked at once
// write at once: a named lock lets one finish before the other writes.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class LinkLog
{
    public const int Keep = 1000;
    const string LockName = @"Local\BrowserSwitch.LinkLog";

    public class Entry
    {
        public DateTime When;
        public string From = "", OpenedIn = "", Why = "", Asked = "", Opened = "", Changes = "";
    }

    public static string File_ { get { return Path.Combine(Config.Dir, "link-log.txt"); } }

    // Whether a browser got the link - not when it was only copied (Cleaner.cs), nor left unopened
    // in the Ask every time window.
    public static bool WentToBrowser(Entry e)
    { return e.OpenedIn != "(copied)" && e.OpenedIn != "(not opened)" && e.OpenedIn != "(no browser)"; }

    static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

    // One line per link: time, app, where it opened, why, the link as it came, the link as opened
    // (empty if unchanged), and what was changed.
    public static void Add(Entry e)
    {
        if (!Config.LogOn) return;
        try
        {
            using (var gate = new Mutex(false, LockName))
            {
                bool mine = false;
                try { mine = gate.WaitOne(3000); } catch (AbandonedMutexException) { mine = true; }
                try
                {
                    string line = string.Join("\t", e.When.ToString("yyyy-MM-dd HH:mm:ss"), Clean(e.From), Clean(e.OpenedIn), Clean(e.Why),
                                              Clean(e.Asked), e.Opened == e.Asked ? "" : Clean(e.Opened), Clean(e.Changes));
                    File.AppendAllText(File_, line + "\r\n", Encoding.UTF8);
                    // keep only the newest ones; checked by size, so most links cost nothing extra
                    if (new FileInfo(File_).Length > 600 * 1024)
                    {
                        var lines = File.ReadAllLines(File_, Encoding.UTF8);
                        File.WriteAllLines(File_, lines.Skip(Math.Max(0, lines.Length - Keep)).ToArray(), Encoding.UTF8);
                    }
                }
                finally { if (mine) gate.ReleaseMutex(); }
            }
        }
        catch (Exception ex) { Program.Note("link log: " + ex.Message); }
    }

    // Newest first.
    public static List<Entry> Read()
    {
        var list = new List<Entry>();
        try
        {
            if (!File.Exists(File_)) return list;
            foreach (string line in File.ReadAllLines(File_, Encoding.UTF8).Reverse().Take(Keep))
            {
                var b = line.Split('\t');
                if (b.Length < 5) continue;
                DateTime when;
                DateTime.TryParse(b[0], out when);
                list.Add(new Entry { When = when, From = b[1], OpenedIn = b[2], Why = b[3], Asked = b[4],
                                     Opened = b.Length > 5 && b[5].Length > 0 ? b[5] : b[4], Changes = b.Length > 6 ? b[6] : "" });
            }
        }
        catch { }
        return list;
    }

    public static void Clear() { try { File.Delete(File_); } catch { } }

    // The short-lived process that handles a link writes the log. Refresh views after writes settle.
    public static void Watch(Control view, Action refresh)
    {
        var watcher = new FileSystemWatcher(Config.Dir, Path.GetFileName(File_)) { SynchronizingObject = view };
        var settle = new System.Windows.Forms.Timer { Interval = 300 };
        FileSystemEventHandler changed = (s, e) => { settle.Stop(); settle.Start(); };
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Deleted += changed;
        settle.Tick += delegate { settle.Stop(); refresh(); };
        view.Disposed += delegate { watcher.Dispose(); settle.Dispose(); };
        watcher.EnableRaisingEvents = true;
    }
}

// The Link log tab: the list, newest first; the chosen link in full underneath; copy it, open it
// again, clear the log, or switch logging off.
class LogPage : UserControl
{
    readonly Action save;
    readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, MultiSelect = false,
                                            HeaderStyle = ColumnHeaderStyle.Nonclickable, HideSelection = false };
    readonly TextBox details = new TextBox { Dock = DockStyle.Bottom, Height = 78, Multiline = true, ReadOnly = true,
                                             BorderStyle = BorderStyle.FixedSingle, BackColor = Ui.Surface, ScrollBars = ScrollBars.Vertical };
    readonly Label count = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(12, 8, 0, 0) };
    readonly Button copy, again, original;
    readonly Label empty = new Label { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ui.Muted, BackColor = Ui.Surface,
                                       UseMnemonic = false };   // over the list while it is empty

    public LogPage(Action save)
    {
        this.save = save;
        Font = new Font("Segoe UI", 9F);
        Dock = DockStyle.Fill;
        Padding = Ui.PagePadding;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false, Padding = new Padding(0, 5, 0, 0) };
        var on = new CheckBox { Text = "Keep a log of links", AutoSize = true, Checked = Config.LogOn, Font = new Font(Font, FontStyle.Bold),
                                Margin = new Padding(3, 5, 3, 3) };
        on.CheckedChanged += delegate { Config.LogOn = on.Checked; save(); ShowEmpty(); };
        top.Controls.Add(on);
        var help = new TabHelp("The Link log tab",
            "# The list",
            "Every link: when, from which app, where it went, what changed - cleaned copies too, as (copied).",
            "Select one: see it in full below.",
            "# The buttons",
            "Copy clean link / Open clean link: work with the address LinkPilot saved after cleaning.",
            "Open original once: send the starting address through your current routing without cleaning it.",
            "Clear log: deletes it. Untick Keep a log to stop.",
            "# Private",
            "Only here: link-log.txt next to LinkPilot, the newest " + LinkLog.Keep + " links. Nothing is sent.");
        top.Controls.Add(count);

        list.Columns.Add("When", 118);
        list.Columns.Add("From", 100);
        list.Columns.Add("Opened in", 120);
        list.Columns.Add("Changed", 70);
        list.Columns.Add("Link", 300);
        list.Resize += delegate { FitLastColumn(); };
        list.SelectedIndexChanged += delegate { ShowSelected(); };
        list.DoubleClick += delegate { CopyLink(); };
        list.Controls.Add(empty);
        list.Resize += delegate { empty.SetBounds(0, 26, list.ClientSize.Width, Math.Max(0, list.ClientSize.Height - 26)); };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                           MinimumSize = new Size(0, 38), Padding = new Padding(0, 4, 0, 0) };
        var refresh = Ui.Button("Refresh", delegate { Fill(); });
        copy = Ui.Button("Copy clean link", delegate { CopyLink(); });
        copy.Enabled = false;
        again = Ui.Button("Open clean link", delegate { OpenAgain(false); });
        again.Enabled = false;
        original = Ui.Button("Open original once", delegate { OpenAgain(true); });
        original.Visible = false;
        var clear = Ui.Button("Clear log", delegate
        {
            if (MessageBox.Show(FindForm(), "Delete the whole link log?", "LinkPilot", MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question) != DialogResult.Yes) return;
            LinkLog.Clear();
            Fill();
        });
        clear.Margin = new Padding(24, 3, 3, 3);   // set apart: it cannot be undone
        buttons.Controls.AddRange(new Control[] { again, original, copy, refresh, clear });

        Controls.Add(list);
        Controls.Add(top);
        Controls.Add(Ui.PageHeader("Link log", "Every link, where it came from and where it went. Kept on this PC.", help));
        Controls.Add(details);
        Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 6 });
        Controls.Add(buttons);
        Fill();

        LinkLog.Watch(this, Fill);
    }

    void FitLastColumn()
    {
        int others = 0;
        for (int i = 0; i < list.Columns.Count - 1; i++) others += list.Columns[i].Width;
        list.Columns[list.Columns.Count - 1].Width = Math.Max(120, list.ClientSize.Width - others - 1);
    }

    void Fill()
    {
        var keep = Selected();
        var entries = LinkLog.Read();
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var e in entries)
        {
            var item = new ListViewItem(e.When == DateTime.MinValue ? "" : e.When.ToString("yyyy-MM-dd HH:mm")) { Tag = e };
            item.SubItems.Add(Friendly(e.From));
            item.SubItems.Add(e.OpenedIn);
            item.SubItems.Add(e.Changes.Length > 0 ? "yes" : "");
            item.SubItems.Add(e.Opened);
            list.Items.Add(item);
        }
        list.EndUpdate();
        count.Text = entries.Count == 0 ? "" : entries.Count + (entries.Count == 1 ? " link" : " links");   // none: the list says so
        details.Text = entries.Count == 0 ? "Links you open from other programs will appear here." : "Select a link to see it in full.";
        ShowEmpty();
        if (keep != null)
            foreach (ListViewItem item in list.Items)
            {
                var e = (LinkLog.Entry)item.Tag;
                if (e.When == keep.When && e.Opened == keep.Opened) { item.Selected = true; item.EnsureVisible(); break; }
            }
        ShowSelected();
    }

    // With no links: why, and what to do.
    void ShowEmpty()
    {
        empty.Visible = list.Items.Count == 0;
        empty.Text = Config.LogOn ? "No links yet - click a link in any app and it shows here."
                                  : "The log is off - tick Keep a log of links above.";
    }

    // "Signal.exe" as "Signal", using the app list's name where it knows the program
    public static string Friendly(string exe)
    {
        if (string.IsNullOrEmpty(exe)) return "(unknown)";
        var app = AppCatalog.ForExe(exe);
        return app != null ? app.Name : Path.GetFileNameWithoutExtension(exe);
    }

    LinkLog.Entry Selected() { return list.SelectedItems.Count > 0 ? (LinkLog.Entry)list.SelectedItems[0].Tag : null; }

    void ShowSelected()
    {
        var e = Selected();
        copy.Enabled = again.Enabled = e != null;
        original.Visible = e != null && !string.Equals(e.Asked, e.Opened, StringComparison.Ordinal);
        if (e == null) return;
        var sb = new StringBuilder();
        sb.Append("Opened link:   " + e.Opened + "\r\n");
        if (e.Changes.Length > 0) sb.Append("Original link:   " + e.Asked + "\r\nChanged:   " + e.Changes + "\r\n");
        sb.Append("From " + Friendly(e.From) + " (" + (e.From.Length > 0 ? e.From : "unknown") + ") - went to " + e.Why);
        details.Text = sb.ToString();
    }

    void CopyLink()
    {
        var e = Selected(); if (e == null) return;
        try { Clipboard.SetText(e.Opened); } catch { }
    }

    // Hands the link on again exactly as a click would - through the rules and the live category.
    void OpenAgain(bool useOriginal)
    {
        var e = Selected(); if (e == null) return;
        string link = useOriginal ? e.Asked : e.Opened;
        try { Program.Launch(Application.ExecutablePath, useOriginal ? "--open-original" : "", link); }
        catch { }
    }
}

class StatisticsPage : UserControl
{
    readonly Label cleaned, opened, openedClean, copiedClean, redirected;
    readonly Label status = new Label { Dock = DockStyle.Fill, ForeColor = Ui.Muted };
    readonly ListView breakdown = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill,
                                                 HeaderStyle = ColumnHeaderStyle.Nonclickable };
    readonly TabControl groups = new TabControl { Dock = DockStyle.Fill };
    List<LinkLog.Entry> cleanedEntries = new List<LinkLog.Entry>();

    public StatisticsPage()
    {
        Dock = DockStyle.Fill;
        Padding = Ui.PagePadding;
        var totals = new TableLayoutPanel { Dock = DockStyle.Top, Height = 248, ColumnCount = 2, RowCount = 4 };
        totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totals.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        totals.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        totals.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        totals.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var summary = Metric("Links cleaned", Ui.HelpBack, out cleaned);
        totals.Controls.Add(summary, 0, 0);
        totals.SetColumnSpan(summary, 2);
        totals.Controls.Add(Metric("Opened", Ui.Soft, out opened), 0, 1);
        totals.Controls.Add(Metric("Cleaned before opening", Ui.Soft, out openedClean), 1, 1);
        totals.Controls.Add(Metric("Cleaned copies", Ui.Soft, out copiedClean), 0, 2);
        totals.Controls.Add(Metric("Links with redirects skipped", Ui.Soft, out redirected), 1, 2);
        totals.Controls.Add(status, 0, 3);
        totals.SetColumnSpan(status, 2);
        foreach (string title in new[] { "Trackers", "Sites", "Source apps" }) groups.TabPages.Add(title);
        breakdown.Columns.Add("Tracker", 260);
        breakdown.Columns.Add("Links affected", 110, HorizontalAlignment.Right);
        breakdown.Resize += delegate { breakdown.Columns[0].Width = Math.Max(130, breakdown.ClientSize.Width - 128); };
        groups.TabPages[0].Controls.Add(breakdown);
        groups.SelectedIndexChanged += delegate
        {
            if (groups.SelectedTab == null) return;
            groups.SelectedTab.Controls.Add(breakdown);
            FillBreakdown();
        };
        Controls.Add(groups);
        Controls.Add(totals);
        Controls.Add(Ui.PageHeader("Statistics", "From the latest " + LinkLog.Keep + " entries in your link log.", null));
        VisibleChanged += delegate { if (Visible) Fill(); };
        LinkLog.Watch(this, () => { if (Visible) Fill(); });
        Fill();
    }

    static Control Metric(string title, Color surface, out Label value)
    {
        var tile = new Panel { Dock = DockStyle.Fill, BackColor = surface, Padding = new Padding(12, 6, 12, 6), Margin = new Padding(3, 4, 3, 4) };
        value = new Label { Dock = DockStyle.Fill, ForeColor = Ui.Ink, Font = new Font("Segoe UI", 17F, FontStyle.Bold) };
        tile.Controls.Add(value);
        tile.Controls.Add(new Label { Text = title, Dock = DockStyle.Bottom, Height = 19, ForeColor = Ui.Muted });
        return tile;
    }

    void Fill()
    {
        var entries = LinkLog.Read();
        var sent = entries.Where(LinkLog.WentToBrowser).ToList();
        cleanedEntries = entries.Where(e => e.Changes.Length > 0 && (e.OpenedIn == "(copied)" || LinkLog.WentToBrowser(e))).ToList();
        cleaned.Text = cleanedEntries.Count.ToString("N0");
        opened.Text = sent.Count.ToString("N0");
        openedClean.Text = cleanedEntries.Count(LinkLog.WentToBrowser).ToString("N0");
        copiedClean.Text = cleanedEntries.Count(e => e.OpenedIn == "(copied)").ToString("N0");
        redirected.Text = cleanedEntries.Count(e => e.Changes.StartsWith("skipped ", StringComparison.Ordinal)).ToString("N0");
        status.Text = Config.Paused ? "LinkPilot is paused. Only existing entries are counted."
                    : !Config.LogOn ? "Link logging is off. Only existing entries are counted."
                    : entries.Count == 0 ? "No link activity logged yet." : "";
        FillBreakdown();
    }

    void FillBreakdown()
    {
        int group = groups.SelectedIndex;
        string title = group == 1 ? "Site" : group == 2 ? "Source app" : "Tracker";
        IEnumerable<string> values = group == 1 ? cleanedEntries.Select(e => SiteOf(e.Opened))
                                   : group == 2 ? cleanedEntries.Select(e => LogPage.Friendly(e.From))
                                                : cleanedEntries.SelectMany(e => Removed(e.Changes));
        var counts = values.Where(value => value.Length > 0).GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
                           .Select(items => new { Name = items.Key, Count = items.Count() })
                           .OrderByDescending(item => item.Count).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase);
        breakdown.BeginUpdate();
        breakdown.Columns[0].Text = title;
        breakdown.Items.Clear();
        foreach (var item in counts)
        {
            var row = new ListViewItem(item.Name);
            row.SubItems.Add(item.Count.ToString("N0"));
            breakdown.Items.Add(row);
        }
        if (breakdown.Items.Count == 0) breakdown.Items.Add("No data yet");
        breakdown.EndUpdate();
    }

    static string SiteOf(string address)
    {
        Uri uri;
        return Uri.TryCreate(address, UriKind.Absolute, out uri) ? uri.IdnHost.TrimEnd('.').ToLowerInvariant() : "";
    }

    static IEnumerable<string> Removed(string change)
    {
        const string prefix = "removed ";
        return change.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)
                     .Where(part => part.StartsWith(prefix, StringComparison.Ordinal))
                     .SelectMany(part => part.Substring(prefix.Length).Split(','))
                     .Select(part => part.Trim()).Where(part => part.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
