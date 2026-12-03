using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DcsShaderCacheCleaner
{
    class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        readonly Header header = new Header();
        readonly Banner banner = new Banner();
        readonly InfoCard dcsCard = new InfoCard { Title = "DCS World" };
        readonly InfoCard gpuCard = new InfoCard { Title = "Graphics driver" };
        readonly Card folderCard = new Card { Title = "Shader cache folders" };
        readonly Label emptyLabel = new Label();
        readonly Label sgLabel = new Label();
        readonly LinkLabel sgChange = new LinkLabel();
        readonly LinkLabel sgReset = new LinkLabel();
        readonly FlatButton btnClean = new FlatButton { Primary = true, Text = "Clear shader caches" };
        readonly FlatButton btnRefresh = new FlatButton { Text = "Refresh" };
        readonly ProgressLine progress = new ProgressLine();
        readonly Label status = new Label();
        readonly System.Windows.Forms.Timer runTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        readonly List<FolderRow> rows = new List<FolderRow>();

        Dictionary<string, string> state;
        string baseDcs, baseGpu, baseKind, baseDate;   // what we compare against
        List<DcsInstall> dcs = new List<DcsInstall>();
        List<GpuInfo> gpus = new List<GpuInfo>();
        bool cleaning, dcsRunning, sgCustom, firstLayout = true;
        string statusOverride;
        Color statusOverrideColor;

        public MainForm()
        {
            using (var g = CreateGraphics()) Theme.S = g.DpiX / 96f;
            Text = "DCS Shader Cache Cleaner";
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Normal;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            foreach (var l in new[] { sgLabel, status, emptyLabel })
            {
                l.AutoSize = false; l.AutoEllipsis = true; l.UseMnemonic = false;
                l.ForeColor = Theme.Dim; l.BackColor = Theme.Bg; l.TextAlign = ContentAlignment.MiddleLeft;
            }
            emptyLabel.BackColor = Theme.Card;
            emptyLabel.Text = "No DCS folder with shader caches found in this Saved Games folder. Use \"Change…\" to pick the right one.";
            emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            foreach (var l in new[] { sgChange, sgReset })
            {
                l.AutoSize = true; l.BackColor = Theme.Bg; l.LinkBehavior = LinkBehavior.HoverUnderline;
                l.LinkColor = Theme.Blue; l.ActiveLinkColor = Theme.AccentHover; l.VisitedLinkColor = Theme.Blue;
            }
            sgChange.Text = "Change…";
            sgReset.Text = "Auto-detect";
            sgChange.LinkClicked += (s, e) => ChangeSavedGames();
            sgReset.LinkClicked += (s, e) => { state.Remove("SavedGames"); State.Save(state); RefreshAll(); };

            btnClean.Click += (s, e) => StartClean();
            btnRefresh.Click += (s, e) => { statusOverride = null; RefreshAll(); };
            progress.Visible = false;
            runTimer.Tick += (s, e) => { bool r = Detect.DcsRunning(); if (r != dcsRunning) { dcsRunning = r; UpdateActions(); } };

            folderCard.Controls.Add(emptyLabel);
            Controls.AddRange(new Control[] { header, banner, dcsCard, gpuCard, sgLabel, sgChange, sgReset, folderCard, progress, status, btnRefresh, btnClean });

            state = State.Load();
            if (!string.IsNullOrEmpty(State.Get(state, "CleanDate")))
            {
                baseDcs = State.Get(state, "CleanDcs"); baseGpu = State.Get(state, "CleanGpu");
                baseKind = "last clean"; baseDate = State.Get(state, "CleanDate");
            }
            else if (!string.IsNullOrEmpty(State.Get(state, "RunDate")))
            {
                baseDcs = State.Get(state, "RunDcs"); baseGpu = State.Get(state, "RunGpu");
                baseKind = "last run"; baseDate = State.Get(state, "RunDate");
            }

            RefreshAll();

            // remember what we saw this run
            state["RunDcs"] = DcsSig(); state["RunGpu"] = GpuSig(); state["RunDate"] = Now();
            State.Save(state);
            runTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4); } catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (cleaning) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm"); }

        string DcsSig() { return State.Encode(dcs.Select(d => new KeyValuePair<string, string>(d.Name, d.Version))); }
        string GpuSig() { return State.Encode(gpus.Select(g => new KeyValuePair<string, string>(g.Name, g.RawVersion))); }

        string SavedGamesPath(out bool custom)
        {
            var o = State.Get(state, "SavedGames");
            custom = !string.IsNullOrEmpty(o) && Directory.Exists(o);
            return custom ? o : Detect.SavedGames();
        }

        void ChangeSavedGames()
        {
            bool custom;
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select your \"Saved Games\" folder (the one that contains the DCS folder).";
                dlg.SelectedPath = SavedGamesPath(out custom);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var p = dlg.SelectedPath;
                // user picked the DCS folder itself -> use its parent
                if (Detect.CacheFolders.Any(c => Directory.Exists(Path.Combine(p, c))))
                    p = Path.GetDirectoryName(p);
                state["SavedGames"] = p;
                State.Save(state);
            }
            RefreshAll();
        }

        // ------------------------------------------------------------------

        void RefreshAll()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                bool custom;
                string sg = SavedGamesPath(out custom);
                sgLabel.Text = "Saved Games:  " + sg + (custom ? "   (chosen manually)" : "   (detected)");
                sgReset.Visible = sgCustom = custom;

                var profiles = Detect.Profiles(sg);
                dcs = Detect.DcsInstalls(profiles);
                gpus = Detect.Gpus();
                dcsRunning = Detect.DcsRunning();

                // keep the user's tick choices across refreshes
                var unticked = new HashSet<string>(rows.Where(r => !r.Checked && r.Info.Exists && r.Info.Files > 0).Select(r => r.Info.Path), StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows) { folderCard.Controls.Remove(r); r.Dispose(); }
                rows.Clear();
                foreach (var prof in profiles)
                    foreach (var c in Detect.CacheFolders)
                    {
                        var info = Detect.Measure(Path.Combine(prof, c));
                        var row = new FolderRow { Info = info, Caption = Path.GetFileName(prof) + "\\" + c, First = rows.Count == 0 };
                        row.Checked = !unticked.Contains(info.Path);
                        row.CheckedChanged += (s, e) => UpdateActions();
                        rows.Add(row);
                        folderCard.Controls.Add(row);
                    }
                emptyLabel.Visible = rows.Count == 0;

                CollectUpdateEvents();
                var latest = updateEvents.Count > 0 ? updateEvents.Max(ev => ev.Key) : (DateTime?)null;
                foreach (var r in rows)
                    r.Stale = latest.HasValue && r.Info.Files > 0 && r.Info.Oldest.HasValue && r.Info.Oldest.Value < latest.Value;

                BuildCards();
                BuildAdvice();
                DoLayout();
                UpdateActions();
            }
            finally { Cursor = Cursors.Default; }
        }

        List<string> changes = new List<string>();

        void BuildCards()
        {
            changes.Clear();
            var oldDcs = State.Decode(baseDcs);
            var oldGpu = State.Decode(baseGpu);
            bool hasBase = baseKind != null;

            dcsCard.Rows.Clear();
            foreach (var d in dcs)
            {
                var row = new InfoRow { Name = d.Name + (d.UpdatedAt.HasValue ? "  ·  updated " + When(d.UpdatedAt) : "  ·  " + d.Path), Value = d.Version };
                string old;
                if (!hasBase) { row.Note = "No history yet - version recorded"; row.NoteColor = Theme.Dim; }
                else if (!oldDcs.TryGetValue(d.Name, out old)) { row.Note = "New - not seen at " + baseKind; row.NoteColor = Theme.Dim; }
                else if (old != d.Version)
                {
                    row.Note = "UPDATED  (was " + old + " at " + baseKind + ")"; row.NoteColor = Theme.Amber;
                    changes.Add(d.Name + " updated: " + old + "  →  " + d.Version);
                }
                else { row.Note = "Unchanged since " + baseKind; row.NoteColor = Theme.Green; }
                dcsCard.Rows.Add(row);
            }
            if (dcs.Count == 0)
                dcsCard.Rows.Add(new InfoRow { Name = "Installation", Value = "Not found", Note = "Version unknown - start DCS once, then refresh", NoteColor = Theme.Amber });

            gpuCard.Rows.Clear();
            foreach (var g in gpus)
            {
                var row = new InfoRow { Name = g.Name + (g.InstalledAt.HasValue ? "  ·  installed " + When(g.InstalledAt) : ""), Value = g.DisplayVersion + (g.IsNvidia ? "   (" + g.RawVersion + ")" : "") };
                string old;
                if (!hasBase) { row.Note = "No history yet - version recorded"; row.NoteColor = Theme.Dim; }
                else if (!oldGpu.TryGetValue(g.Name, out old)) { row.Note = "New - not seen at " + baseKind; row.NoteColor = Theme.Amber; changes.Add("New graphics card: " + g.Name); }
                else if (old != g.RawVersion)
                {
                    var oldShow = Detect.FriendlyDriverVersion(g.Name, old);
                    row.Note = "UPDATED  (was " + oldShow + " at " + baseKind + ")"; row.NoteColor = Theme.Amber;
                    changes.Add((g.IsNvidia ? "NVIDIA" : "Graphics") + " driver updated: " + oldShow + "  →  " + g.DisplayVersion);
                }
                else { row.Note = "Unchanged since " + baseKind; row.NoteColor = Theme.Green; }
                gpuCard.Rows.Add(row);
            }
            if (gpus.Count == 0)
                gpuCard.Rows.Add(new InfoRow { Name = "Graphics card", Value = "Not detected", Note = "Could not read the driver version", NoteColor = Theme.Amber });

            dcsCard.Invalidate(); gpuCard.Invalidate();
        }

        static string When(DateTime? t) { return t.HasValue ? t.Value.ToString("yyyy-MM-dd HH:mm") : "unknown"; }

        // (time, description) of every DCS update and driver install we can date
        readonly List<KeyValuePair<DateTime, string>> updateEvents = new List<KeyValuePair<DateTime, string>>();

        void CollectUpdateEvents()
        {
            updateEvents.Clear();
            foreach (var d in dcs)
                if (d.UpdatedAt.HasValue)
                    updateEvents.Add(new KeyValuePair<DateTime, string>(d.UpdatedAt.Value, d.Name + " " + d.Version + " updated on " + When(d.UpdatedAt)));
            foreach (var g in gpus)
                if (g.InstalledAt.HasValue)
                    updateEvents.Add(new KeyValuePair<DateTime, string>(g.InstalledAt.Value,
                        (g.IsNvidia ? "NVIDIA driver " : "Graphics driver ") + g.DisplayVersion + " installed on " + When(g.InstalledAt)));
        }

        void BuildAdvice()
        {
            long files = rows.Sum(r => r.Info.Files);
            long bytes = rows.Sum(r => r.Info.Bytes);
            string since = baseKind == null ? "" : baseKind + " (" + baseDate + ")";
            DateTime? oldest = null;
            foreach (var r in rows)
                if (r.Info.Files > 0 && r.Info.Oldest.HasValue && (oldest == null || r.Info.Oldest.Value < oldest.Value)) oldest = r.Info.Oldest;
            const string why = "Old shaders can cause stutters, graphics glitches or crashes. DCS rebuilds them automatically on the next start (the first load takes a bit longer).";

            if (rows.Count == 0)
            {
                Set(Theme.Red, '!', "No DCS shader cache folders found",
                    "Expected fxo and metashaders2 in a DCS folder inside Saved Games. If DCS uses another location, click \"Change…\" and select your Saved Games folder.");
            }
            else if (files == 0)
            {
                Set(Theme.Green, '✓', "The shader caches are already empty",
                    "Nothing to do. DCS will rebuild the shaders the next time it starts.");
            }
            else if (updateEvents.Count > 0 && oldest.HasValue)
            {
                // Compare dates: are there cache files older than the latest update?
                var newer = updateEvents.Where(ev => ev.Key > oldest.Value).OrderByDescending(ev => ev.Key).Select(ev => ev.Value).ToList();
                if (newer.Count > 0)
                {
                    Set(Theme.Amber, '!', "The shader caches are older than the latest update - clearing is recommended",
                        string.Join("\n", newer) + "\nThe oldest cache file is from " + When(oldest) + ".\n" + why);
                }
                else
                {
                    var latest = updateEvents.OrderByDescending(ev => ev.Key).First();
                    var earlier = changes.ToList();
                    if (earlier.Count > 0)
                    {
                        // DCS already rebuilt the caches after the update: accept the current versions as the new baseline
                        state["CleanDcs"] = DcsSig(); state["CleanGpu"] = GpuSig(); state["CleanDate"] = When(oldest);
                        State.Save(state);
                        baseDcs = state["CleanDcs"]; baseGpu = state["CleanGpu"]; baseKind = "last clean"; baseDate = state["CleanDate"];
                        BuildCards();
                    }
                    Set(Theme.Green, '✓', "The shader caches were rebuilt after the latest update",
                        "Latest update: " + latest.Value + ". The oldest cache file is from " + When(oldest) + ", so it is newer. " +
                        (earlier.Count > 0 ? "The versions changed since " + since + ", but DCS has already rebuilt the caches since then. " : "") +
                        "Clearing is not needed; you can still do it if you see graphics problems.");
                }
            }
            else if (changes.Count > 0)
            {
                Set(Theme.Amber, '!', "Update detected since " + since + " - clearing the shader caches is recommended",
                    string.Join("\n", changes) + "\n" + why);
            }
            else if (baseKind == null)
            {
                Set(Theme.Blue, 'i', "First run - no version history yet",
                    "The current DCS and graphics driver versions are now recorded, so from now on this tool tells you when an update happened. " +
                    "If you updated DCS or your driver recently, clear the caches now (" + Theme.Bytes(bytes) + ").");
            }
            else
            {
                Set(Theme.Green, '✓', "No DCS or driver update since " + since,
                    "Clearing the shader caches is not needed. You can still do it if you see graphics problems (" + Theme.Bytes(bytes) + " in " + files.ToString("N0") + " files).");
            }
        }

        void Set(Color c, char glyph, string head, string body)
        {
            banner.Stripe = c; banner.Glyph = glyph; banner.Heading = head; banner.Body = body;
            banner.Invalidate();
        }

        void DoLayout()
        {
            int W = Theme.D(780), pad = Theme.D(20), gap = Theme.D(12), inner = W - 2 * pad;
            SuspendLayout();
            header.SetBounds(0, 0, W, Theme.D(84));
            int y = header.Bottom + Theme.D(16);

            banner.SetBounds(pad, y, inner, banner.MeasureHeight(inner));
            y = banner.Bottom + gap;

            int cw = (inner - gap) / 2;
            int ch = Math.Max(dcsCard.PreferredHeight, gpuCard.PreferredHeight);
            dcsCard.SetBounds(pad, y, cw, ch);
            gpuCard.SetBounds(pad + cw + gap, y, inner - cw - gap, ch);
            y = dcsCard.Bottom + Theme.D(10);

            int lh = Theme.D(24);
            sgReset.Location = new Point(W - pad - sgReset.PreferredWidth, y + (lh - sgReset.PreferredHeight) / 2);
            sgChange.Location = new Point((sgCustom ? sgReset.Left - Theme.D(12) : W - pad) - sgChange.PreferredWidth, y + (lh - sgChange.PreferredHeight) / 2);
            sgLabel.SetBounds(pad + Theme.D(2), y, sgChange.Left - pad - Theme.D(10), lh);
            y += lh + Theme.D(6);

            int rh = Theme.D(50), top = Theme.D(36);
            int fh = top + Math.Max(1, rows.Count) * rh + Theme.D(8);
            folderCard.SetBounds(pad, y, inner, fh);
            for (int i = 0; i < rows.Count; i++) rows[i].SetBounds(Theme.D(1), top + i * rh, inner - Theme.D(2), rh);
            emptyLabel.SetBounds(Theme.D(16), top, inner - Theme.D(32), rh);
            y = folderCard.Bottom + Theme.D(16);

            int bh = Theme.D(38), bw = Theme.D(190), rw = Theme.D(100);
            btnClean.SetBounds(W - pad - bw, y, bw, bh);
            btnRefresh.SetBounds(btnClean.Left - Theme.D(10) - rw, y, rw, bh);
            status.SetBounds(pad + Theme.D(2), y, btnRefresh.Left - pad - Theme.D(14), progress.Visible ? Theme.D(24) : bh);
            progress.SetBounds(pad + Theme.D(2), y + Theme.D(28), status.Width, Theme.D(6));
            y += bh + pad;

            ClientSize = new Size(W, y);
            ResumeLayout();
            if (firstLayout)
            {
                firstLayout = false;
                var wa = Screen.FromControl(this).WorkingArea;
                Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
            }
            Invalidate(true);
        }

        void UpdateActions()
        {
            var sel = rows.Where(r => r.Checked).ToList();
            long files = sel.Sum(r => r.Info.Files), bytes = sel.Sum(r => r.Info.Bytes);
            btnClean.Enabled = !cleaning && !dcsRunning && files > 0;
            btnRefresh.Enabled = !cleaning;
            sgChange.Enabled = sgReset.Enabled = !cleaning;
            foreach (var r in rows) r.Enabled = !cleaning;
            btnClean.Text = files > 0 ? "Clear " + Theme.Bytes(bytes) : "Clear shader caches";
            if (cleaning) return;

            if (dcsRunning) { status.ForeColor = Theme.Red; status.Text = "DCS is running - close it before clearing the shader caches."; }
            else if (statusOverride != null) { status.ForeColor = statusOverrideColor; status.Text = statusOverride; }
            else if (files > 0) { status.ForeColor = Theme.Dim; status.Text = "Selected: " + files.ToString("N0") + " files in " + sel.Count + " folder" + (sel.Count == 1 ? "" : "s") + ". The folders themselves are kept."; }
            else { status.ForeColor = Theme.Dim; status.Text = "Nothing selected to clear."; }
        }

        // ------------------------------------------------------------------

        void StartClean()
        {
            if (cleaning) return;
            if (Detect.DcsRunning()) { dcsRunning = true; UpdateActions(); return; }
            var targets = rows.Where(r => r.Checked).Select(r => r.Info).ToList();
            if (targets.Count == 0) return;
            long total = targets.Sum(t => t.Files);

            var msg = "Delete " + total.ToString("N0") + " files (" + Theme.Bytes(targets.Sum(t => t.Bytes)) + ") from:\n\n" +
                      string.Join("\n", targets.Select(t => t.Path)) +
                      "\n\nDCS rebuilds these shader caches on its next start.";
            if (MessageBox.Show(this, msg, "Clear shader caches", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            cleaning = true;
            statusOverride = null;
            progress.Value = 0;
            progress.Visible = true;
            DoLayout();
            UpdateActions();
            status.ForeColor = Theme.Text;
            status.Text = "Clearing…";

            var t0 = new Thread(() =>
            {
                long done = 0, failed = 0, freed = 0;
                foreach (var t in targets)
                {
                    var di = new DirectoryInfo(t.Path);
                    FileInfo[] files;
                    try { files = di.GetFiles("*", SearchOption.AllDirectories); } catch { failed++; continue; }
                    foreach (var f in files)
                    {
                        try
                        {
                            long len = f.Length;
                            if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes = FileAttributes.Normal;
                            f.Delete();
                            freed += len; done++;
                        }
                        catch { failed++; }
                        if ((done + failed) % 150 == 0)
                        {
                            long d = done + failed, fr = freed;
                            BeginInvoke((Action)(() =>
                            {
                                progress.Value = total > 0 ? (float)d / total : 1;
                                status.Text = "Clearing…  " + d.ToString("N0") + " / " + total.ToString("N0") + " files  (" + Theme.Bytes(fr) + ")";
                            }));
                        }
                    }
                    try { foreach (var sub in di.GetDirectories()) { try { sub.Delete(true); } catch { } } } catch { }
                }
                BeginInvoke((Action)(() => FinishClean(done, failed, freed)));
            });
            t0.IsBackground = true;
            t0.Start();
        }

        void FinishClean(long done, long failed, long freed)
        {
            cleaning = false;
            progress.Visible = false;
            if (failed == 0)
            {
                state["CleanDcs"] = DcsSig(); state["CleanGpu"] = GpuSig(); state["CleanDate"] = Now();
                State.Save(state);
                baseDcs = state["CleanDcs"]; baseGpu = state["CleanGpu"]; baseKind = "last clean"; baseDate = state["CleanDate"];
                statusOverride = "Done - removed " + done.ToString("N0") + " files, " + Theme.Bytes(freed) + " freed.";
                statusOverrideColor = Theme.Green;
            }
            else
            {
                statusOverride = "Removed " + done.ToString("N0") + " files, but " + failed.ToString("N0") + " could not be deleted (in use?). Close DCS and try again.";
                statusOverrideColor = Theme.Amber;
            }
            RefreshAll();
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--write-icon") { Logo.WriteIcon(args[1]); return 0; }
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
