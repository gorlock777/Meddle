// Meddle - tiny framework-dependent (.NET Framework 4.8 in-box) WinForms build.
// Build: build.cmd  (csc.exe, references WinForms + Drawing only)
// Headless verify: Meddle.exe --selftest
using System;
using System.Collections.Generic;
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
using Meddle;

namespace Meddle48
{
    static class Palette
    {
        public static readonly Color Bg = Color.FromArgb(15, 15, 14);
        public static readonly Color Panel = Color.FromArgb(22, 22, 20);
        public static readonly Color PanelHi = Color.FromArgb(31, 30, 27);
        public static readonly Color Side = Color.FromArgb(18, 18, 16);
        public static readonly Color Text = Color.FromArgb(235, 232, 225);
        public static readonly Color Muted = Color.FromArgb(154, 150, 141);
        public static readonly Color Faint = Color.FromArgb(110, 106, 97);
        public static readonly Color Line = Color.FromArgb(38, 36, 31);
        public static readonly Color LineStrong = Color.FromArgb(58, 55, 47);
        public static readonly Color Accent = Color.FromArgb(224, 180, 90);
        public static readonly Color AccentFg = Color.FromArgb(20, 20, 18);
        public static readonly Color Success = Color.FromArgb(143, 191, 127);
        public static readonly Color Warn = Color.FromArgb(214, 164, 65);
        public static readonly Color Danger = Color.FromArgb(214, 108, 95);
    }

    class Fonts
    {
        public static FontFamily Family = new FontFamily("Segoe UI");
        public static Font F(float size, FontStyle style) { return new Font(Family, size, style); }
    }

    class CheckSquare : UserControl
    {
        public bool Checked = true;
        public Action OnChanged;
        public CheckSquare()
        {
            Width = 17; Height = 17;
            Cursor = Cursors.Hand;
            TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 2, Height - 2);
            using (GraphicsPath path = RoundRect(r.X, r.Y, r.Width, r.Height, 3))
            {
                if (Checked)
                {
                    using (SolidBrush b = new SolidBrush(Palette.Accent)) g.FillPath(b, path);
                    float s = Width / 17f;
                    PointF[] pts = new PointF[] {
                        new PointF(4.5f * s, 9f * s), new PointF(7.5f * s, 12.2f * s), new PointF(13f * s, 5.2f * s) };
                    using (Pen pen = new Pen(Palette.AccentFg, 2.0f * s))
                    {
                        pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, pts);
                    }
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Palette.Panel)) g.FillPath(b, path);
                    using (Pen pen = new Pen(Palette.LineStrong, 1.2f)) g.DrawPath(pen, path);
                }
            }
        }
        static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(x, y, r, r, 180, 90); p.AddArc(x + w - r, y, r, r, 270, 90);
            p.AddArc(x + w - r, y + h - r, r, r, 0, 90); p.AddArc(x, y + h - r, r, r, 90, 90);
            p.CloseFigure();
            return p;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Checked = !Checked;
                Invalidate();
                if (OnChanged != null) OnChanged();
            }
            base.OnMouseDown(e);
        }
    }

    class FlatButton : Button
    {
        public Color NormalBg = Color.Transparent;
        public Color HoverBg = Color.Transparent;
        public Color BorderCol = Color.Transparent;
        bool hover, pressed;
        public FlatButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            TabStop = false;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaintBackground(PaintEventArgs pe) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill;
            Color fg = ForeColor;
            if (!Enabled) { fill = Color.FromArgb(39, 39, 42); fg = Palette.Muted; }
            else if (hover || pressed) fill = HoverBg.A > 0 ? HoverBg : (NormalBg.A > 0 ? NormalBg : BackColor);
            else fill = NormalBg.A > 0 ? NormalBg : BackColor;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundRect(r.X, r.Y, r.Width, r.Height, 3))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                if (BorderCol.A > 0) { using (Pen pen = new Pen(BorderCol)) g.DrawPath(pen, path); }
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(x, y, r, r, 180, 90); p.AddArc(x + w - r, y, r, r, 270, 90);
            p.AddArc(x + w - r, y + h - r, r, r, 0, 90); p.AddArc(x, y + h - r, r, r, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class PillLabel : Label
    {
        public Color DotColor = Palette.Muted;
        public PillLabel()
        {
            AutoSize = true;
            Height = 26;
            Padding = new Padding(16, 4, 8, 4);
            Font = Fonts.F(10f, FontStyle.Regular);
            ForeColor = Palette.Muted;
            BackColor = Palette.Bg;
            Margin = new Padding(0, 0, 0, 3);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(DotColor)) g.FillEllipse(b, 4, (Height - 6) / 2, 6, 6);
        }
    }

    // wheel-scrolled viewport with thin visual scrollbar: outer clips, inner positioned by Top
    class WheelViewport : Panel
    {
        public Panel Inner;
        public int Offset;
        public int RowStep;
        Panel bar;
        bool dragging;
        int dragStartY, dragStartOffset;
        const int BarW = 6;
        public WheelViewport()
        {
            Inner = new Panel { Location = new Point(0, 0), Width = Width };
            bar = new Panel { Width = BarW, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
            bar.Paint += PaintBar;
            bar.MouseDown += BarMouseDown;
            bar.MouseMove += BarMouseMove;
            bar.MouseUp += delegate { dragging = false; };
            Controls.Add(Inner);
            Controls.Add(bar);
            bar.BringToFront();
        }
        public void LayoutInner()
        {
            int h = 0;
            foreach (Control c in Inner.Controls) h = Math.Max(h, c.Bottom);
            Inner.Height = h;
            bool needBar = Inner.Height > ClientSize.Height && ClientSize.Height > 0;
            Inner.Width = Math.Max(0, ClientSize.Width - (needBar ? BarW + 4 : 0));
            bar.Visible = needBar;
            bar.Location = new Point(ClientSize.Width - BarW, 0);
            bar.Height = ClientSize.Height;
            bar.BringToFront();
            Clamp();
        }
        public void Clamp()
        {
            int max = Math.Max(0, Inner.Height - ClientSize.Height);
            if (Offset < 0) Offset = 0;
            if (Offset > max) Offset = max;
            Inner.Top = -Offset;
            if (bar.Visible) bar.Invalidate();
        }
        int Snap(int target)
        {
            if (RowStep <= 0) return target;
            return (int)Math.Round((double)target / RowStep) * RowStep;
        }
        public void ScrollBy(int delta)
        {
            int target = Offset - delta;
            if (RowStep > 0)
            {
                int snapped = Snap(target);
                if (snapped == Offset && Math.Abs(delta) >= RowStep / 2)
                    snapped = Offset + (delta > 0 ? RowStep : -RowStep);
                target = snapped;
            }
            Offset = target;
            Clamp();
        }
        Rectangle ThumbRect()
        {
            int viewH = ClientSize.Height;
            int contentH = Math.Max(1, Inner.Height);
            int thumbH = Math.Max(24, (int)((long)viewH * viewH / contentH));
            int maxOff = Math.Max(1, contentH - viewH);
            int track = Math.Max(1, viewH - thumbH);
            int y = (int)((long)Offset * track / maxOff);
            return new Rectangle(0, y, BarW, thumbH);
        }
        void PaintBar(object sender, PaintEventArgs e)
        {
            if (Inner.Height <= ClientSize.Height) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush track = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                g.FillRectangle(track, 2, 0, 2, bar.Height);
            Rectangle tr = ThumbRect();
            using (GraphicsPath p = new GraphicsPath())
            {
                int r = 3;
                p.AddArc(tr.X, tr.Y, r * 2, r * 2, 180, 90);
                p.AddArc(tr.Right - r * 2, tr.Y, r * 2, r * 2, 270, 90);
                p.AddArc(tr.Right - r * 2, tr.Bottom - r * 2, r * 2, r * 2, 0, 90);
                p.AddArc(tr.X, tr.Bottom - r * 2, r * 2, r * 2, 90, 90);
                p.CloseFigure();
                using (SolidBrush b = new SolidBrush(dragging ? Palette.Accent : Palette.LineStrong))
                    g.FillPath(b, p);
            }
        }
        void BarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Rectangle tr = ThumbRect();
            if (tr.Contains(e.Location))
            {
                dragging = true;
                dragStartY = e.Y;
                dragStartOffset = Offset;
                bar.Invalidate();
            }
            else
            {
                int viewH = ClientSize.Height;
                int contentH = Math.Max(1, Inner.Height);
                int thumbH = tr.Height;
                int track = Math.Max(1, viewH - thumbH);
                int targetY = Math.Max(0, Math.Min(track, e.Y - thumbH / 2));
                Offset = Snap((int)((long)targetY * Math.Max(0, contentH - viewH) / track));
                Clamp();
            }
        }
        void BarMouseMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            int viewH = ClientSize.Height;
            int contentH = Math.Max(1, Inner.Height);
            int maxOff = Math.Max(0, contentH - viewH);
            int thumbH = ThumbRect().Height;
            int track = Math.Max(1, viewH - thumbH);
            Offset = Snap(dragStartOffset + (int)((long)(e.Y - dragStartY) * maxOff / track));
            Clamp();
        }
    }

    class MainForm : Form, IMessageFilter
    {
        Dictionary<string, CheckSquare> toggles = new Dictionary<string, CheckSquare>();
        Label lblVersion, lblState, lblBackup, lblRunning, lblCount;
        Label dotState, dotBackup, dotRunning;
        TextBox pathBox;
        Button btnPatch, btnRestore, btnLaunch;
        CheckSquare autoClose;
        ToolTip featureTip = CreateFeatureTip();
        WheelViewport featuresView, logView;
        Panel featuresInner, logInner;
        public List<string> logLines = new List<string>();
        string lastResolvedAsar;
        bool suppressPathLog;
        volatile bool isBusy;
        System.Windows.Forms.Timer statusTimer;
        string lastPatchCacheKey;
        bool lastPatchCacheVal;

        const int W = 1125, H = 875;

        string SettingsFile { get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "meddle-patches.txt"); } }

        public MainForm()
        {
            Text = "Meddle";
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(W, H);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Palette.Bg;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Fonts.F(11f, FontStyle.Regular);
            DoubleBuffered = true;
            SetRoundedRegion();

            BuildSidebar();
            BuildContent();
            Application.AddMessageFilter(this);

            bool found = Engine.Detect(null);
            if (found)
            {
                suppressPathLog = true;
                pathBox.Text = Engine.InstallRoot;
                pathBox.SelectionStart = 0;
                pathBox.SelectionLength = 0;
                suppressPathLog = false;
                lastResolvedAsar = Engine.AsarPath;
                AddLog("Success", "Medal directory found at '" + Engine.InstallRoot + "'");
                AddLog("Info", IsPatched() ? "Medal is already patched. Patch rebuilds from the backup; Restore reverts." : "Ready for patching.");
            }
            else
            {
                AddLog("Error", "Medal install not found. Browse to your Medal folder.");
            }
            RefreshStatus();

            statusTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            statusTimer.Tick += delegate { if (!isBusy && !IsDisposed) RefreshStatus(); };
            statusTimer.Start();
        }

        void SetRoundedRegion()
        {
            GraphicsPath path = new GraphicsPath();
            int r = 8;
            int w = ClientSize.Width, h = ClientSize.Height;
            path.AddArc(0, 0, r, r, 180, 90); path.AddArc(w - r, 0, r, r, 270, 90);
            path.AddArc(w - r, h - r, r, r, 0, 90); path.AddArc(0, h - r, r, r, 90, 90);
            path.CloseFigure();
            Region = new Region(path);
        }

        Label MkLabel(string text, float size, FontStyle style, Color color, int x, int y, int w)
        {
            Label l = new Label { Text = text, Font = Fonts.F(size, style), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y), Width = w, AutoSize = false, Height = (int)(size * 4.5f) + 14 };
            return l;
        }

        FlatButton MkGhost(string text, int x, int y, int w, int h, EventHandler onClick, Color parentBg)
        {
            FlatButton b = new FlatButton
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, h),
                BackColor = parentBg, ForeColor = Palette.Text,
                Font = Fonts.F(10.5f, FontStyle.Bold),
                NormalBg = Color.Transparent, HoverBg = Palette.PanelHi, BorderCol = Palette.LineStrong
            };
            b.Click += onClick;
            return b;
        }

        static ToolTip CreateFeatureTip()
        {
            ToolTip tip = new ToolTip();
            tip.OwnerDraw = true;
            tip.ShowAlways = true;
            tip.UseAnimation = true;
            tip.BackColor = Palette.Panel;
            tip.ForeColor = Palette.Muted;
            tip.Popup += delegate (object s, PopupEventArgs e)
            {
                ToolTip t = (ToolTip)s;
                Font f = Fonts.F(9.5f, FontStyle.Regular);
                Size sz = TextRenderer.MeasureText(t.GetToolTip(e.AssociatedControl), f, new Size(430, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                e.ToolTipSize = new Size(sz.Width + 22, sz.Height + 16);
                f.Dispose();
            };
            tip.Draw += delegate (object s, DrawToolTipEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                using (GraphicsPath path = RoundRect(r.X, r.Y, r.Width, r.Height, 6))
                {
                    using (SolidBrush b = new SolidBrush(Palette.Panel))
                        g.FillPath(b, path);
                    using (Pen pen = new Pen(Palette.LineStrong)) g.DrawPath(pen, path);
                }
                using (Font f = Fonts.F(9.5f, FontStyle.Regular))
                    TextRenderer.DrawText(g, e.ToolTipText, f, new Rectangle(11, 8, e.Bounds.Width - 22, e.Bounds.Height - 16),
                        Palette.Muted, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top);
            };
            return tip;
        }
        static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(x, y, r, r, 180, 90); p.AddArc(x + w - r, y, r, r, 270, 90);
            p.AddArc(x + w - r, y + h - r, r, r, 0, 90); p.AddArc(x, y + h - r, r, r, 90, 90);
            p.CloseFigure();
            return p;
        }

        void BuildSidebar()
        {
            Panel side = new Panel { Location = new Point(0, 0), Size = new Size(290, H), BackColor = Palette.Side };
            Controls.Add(side);

            // logo mark (embedded PNG)
            PictureBox logo = new PictureBox { Location = new Point(25, 24), Size = new Size(44, 44), SizeMode = PictureBoxSizeMode.StretchImage, BackColor = Color.Transparent };
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                {
                    if (s != null) { using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); ms.Position = 0; using (Image tmpImg = Image.FromStream(ms)) logo.Image = new Bitmap(tmpImg); } }
                }
            }
            catch { }
            side.Controls.Add(logo);
            Label brandT = MkLabel("Meddle", 14f, FontStyle.Bold, Palette.Text, 88, 28, 195); brandT.AutoSize = true; side.Controls.Add(brandT);
            Label ver = MkLabel("v1.0.0", 9f, FontStyle.Regular, Palette.Muted, 88, 56, 120); ver.Height = 34; side.Controls.Add(ver);

            Panel div = new Panel { Location = new Point(25, 92), Size = new Size(240, 1), BackColor = Palette.Line };
            side.Controls.Add(div);

            Label stH = MkLabel("Status", 9.5f, FontStyle.Regular, Palette.Muted, 46, 112, 150); stH.AutoSize = true; side.Controls.Add(stH);
            int y = 142;
            lblVersion = AddStatusRow(side, "Medal version", y, out dotState); y += 40;
            lblState = AddStatusRow(side, "Install state", y, out dotState); y += 40;
            lblBackup = AddStatusRow(side, "Backup", y, out dotBackup); y += 40;
            lblRunning = AddStatusRow(side, "Medal app", y, out dotRunning); y += 40;
            // fix dot refs properly below in RefreshStatus by tag
            foreach (Control c in side.Controls) { Label l = c as Label; if (l != null && l.Tag is string) { string t = (string)l.Tag; if (t == "dotState") dotState = l; if (t == "dotBackup") dotBackup = l; if (t == "dotRunning") dotRunning = l; } }

            autoClose = new CheckSquare { Location = new Point(25, 644) };
            side.Controls.Add(autoClose);
            Label acl = MkLabel("Close Medal before patching", 10f, FontStyle.Regular, Palette.Muted, 84, 642, 180);
            acl.Height = 58; side.Controls.Add(acl);

            btnRestore = MkGhost("Restore Original", 25, 706, 240, 42, delegate { RunRestore(); }, Palette.Side);
            side.Controls.Add(btnRestore);
            btnLaunch = MkGhost("Launch Medal", 25, 756, 240, 42, delegate (object s2, EventArgs e2)
            {
                if (Engine.ExePath != null && File.Exists(Engine.ExePath))
                {
                    try { Process.Start(Engine.ExePath); AddLog("Info", "Launching Medal..."); RefreshStatus(); }
                    catch (Exception ex) { AddLog("Error", "Could not launch Medal: " + ex.Message); }
                }
            }, Palette.Side);
            side.Controls.Add(btnLaunch);

            Panel line1px = new Panel { Location = new Point(290, 0), Size = new Size(1, H), BackColor = Palette.Line };
            Controls.Add(line1px);
        }

        Label AddStatusRow(Panel parent, string name, int y, out Label dot)
        {
            dot = new Label { Text = "●", Font = new Font("Segoe UI", 7f), ForeColor = Palette.Muted, BackColor = Color.Transparent, AutoSize = true, Location = new Point(25, y + 1) };
            if (name == "Install state") dot.Tag = "dotState";
            if (name == "Backup") dot.Tag = "dotBackup";
            if (name == "Medal app") dot.Tag = "dotRunning";
            parent.Controls.Add(dot);
            Label lab = MkLabel(name, 9.5f, FontStyle.Regular, Palette.Muted, 46, y, 160);
            lab.AutoSize = true;
            parent.Controls.Add(lab);
            Label val = MkLabel("", 9.5f, FontStyle.Bold, Palette.Text, 0, y, 0);
            val.AutoSize = true;
            val.Tag = y;
            parent.Controls.Add(val);
            return val;
        }
        void PlaceValueRight(Label val)
        {
            if (val == null) return;
            val.Left = 265 - val.Width;
            if (val.Tag is int) val.Top = (int)val.Tag;
        }

        void BuildContent()
        {
            Panel content = new Panel { Location = new Point(291, 0), Size = new Size(W - 291, H), BackColor = Palette.Bg };
            Controls.Add(content);

            // topbar (draggable)
            Panel top = new Panel { Location = new Point(28, 14), Size = new Size(W - 291 - 56, 44), BackColor = Palette.Bg };
            content.Controls.Add(top);
            Label title = MkLabel("Patcher", 12.5f, FontStyle.Bold, Palette.Text, 0, 2, 160); top.Controls.Add(title);
            Label sub = MkLabel("Medal desktop client", 9f, FontStyle.Regular, Palette.Faint, 0, 24, 200); sub.AutoSize = true; top.Controls.Add(sub);
            Button btnMin = new Button { Text = "—", TabStop = false, Location = new Point(top.Width - 84, 2), Size = new Size(36, 36), FlatStyle = FlatStyle.Flat, ForeColor = Palette.Muted, Font = Fonts.F(11f, FontStyle.Regular), Cursor = Cursors.Hand };
            btnMin.FlatAppearance.BorderSize = 0; btnMin.FlatAppearance.MouseOverBackColor = Palette.PanelHi;
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            top.Controls.Add(btnMin);
            Button btnClose = new Button { Text = "×", TabStop = false, Location = new Point(top.Width - 42, 2), Size = new Size(36, 36), FlatStyle = FlatStyle.Flat, ForeColor = Palette.Muted, Font = Fonts.F(12f, FontStyle.Regular), Cursor = Cursors.Hand };
            btnClose.FlatAppearance.BorderSize = 0; btnClose.FlatAppearance.MouseOverBackColor = Palette.PanelHi;
            btnClose.MouseEnter += delegate { btnClose.ForeColor = Palette.Text; };
            btnClose.MouseLeave += delegate { btnClose.ForeColor = Palette.Muted; };
            btnClose.Click += delegate { Close(); };
            top.Controls.Add(btnClose);
            foreach (Control c in top.Controls) if (!(c is Button)) c.MouseDown += TopDrag;
            top.MouseDown += TopDrag;

            // install path
            Panel pathPanel = new Panel { Location = new Point(28, 74), Size = new Size(W - 291 - 56, 42), BackColor = Palette.Panel };
            pathPanel.Paint += delegate (object s, PaintEventArgs e) { using (Pen p = new Pen(Palette.Line)) e.Graphics.DrawRectangle(p, 0, 0, pathPanel.Width - 1, pathPanel.Height - 1); };
            content.Controls.Add(pathPanel);
            Label pl = MkLabel("Install path", 10f, FontStyle.Regular, Palette.Muted, 14, 13, 134); pathPanel.Controls.Add(pl);
            Panel pdiv = new Panel { Location = new Point(152, 6), Size = new Size(1, 30), BackColor = Palette.Line }; pathPanel.Controls.Add(pdiv);
            pathBox = new TextBox { BorderStyle = BorderStyle.None, BackColor = Palette.Panel, ForeColor = Palette.Text, Font = Fonts.F(10.5f, FontStyle.Bold), Location = new Point(164, 12), Width = pathPanel.Width - 164 - 92 };
            pathBox.TextChanged += OnPathChanged;
            pathPanel.Controls.Add(pathBox);
            FlatButton btnBrowse = MkGhost("Browse", pathPanel.Width - 84, 6, 72, 30, delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select Medal install folder";
                    if (Engine.InstallRoot != null && Directory.Exists(Engine.InstallRoot)) dlg.SelectedPath = Engine.InstallRoot;
                    if (dlg.ShowDialog() == DialogResult.OK) pathBox.Text = dlg.SelectedPath;
                }
            }, Palette.Panel);
            btnBrowse.Font = Fonts.F(10f, FontStyle.Bold);
            pathPanel.Controls.Add(btnBrowse);

            // features header
            Label fh = MkLabel("Features", 9.5f, FontStyle.Regular, Palette.Muted, 28, 134, 150); content.Controls.Add(fh);
            lblCount = MkLabel("", 9.5f, FontStyle.Regular, Palette.Muted, W - 291 - 56 - 120, 134, 120);
            lblCount.Height = 20;
            lblCount.TextAlign = ContentAlignment.TopRight;
            content.Controls.Add(lblCount);

            // features viewport
            featuresView = new WheelViewport { Location = new Point(28, 158), Size = new Size(W - 291 - 56, 324), BackColor = Palette.Bg };
            content.Controls.Add(featuresView);
            featuresInner = featuresView.Inner;
            BuildFeatureRows();
            UpdateCount();

            // log header + copy
            Label lh = MkLabel("Log", 9.5f, FontStyle.Regular, Palette.Muted, 28, 494, 80); content.Controls.Add(lh);
            FlatButton btnCopy = MkGhost("Copy", W - 291 - 56 - 76, 488, 76, 26, delegate
            {
                try { Clipboard.SetText(string.Join("\r\n", logLines.ToArray())); AddLog("Info", "Log copied to clipboard."); } catch { }
            }, Palette.Bg);
            btnCopy.Font = Fonts.F(10f, FontStyle.Bold);
            content.Controls.Add(btnCopy);

            // log viewport
            Panel logBorder = new Panel { Location = new Point(28, 520), Size = new Size(W - 291 - 56, 155), BackColor = Palette.Panel };
            logBorder.Paint += delegate (object s, PaintEventArgs e) { using (Pen p = new Pen(Palette.Line)) e.Graphics.DrawRectangle(p, 0, 0, logBorder.Width - 1, logBorder.Height - 1); };
            content.Controls.Add(logBorder);
            logView = new WheelViewport { Location = new Point(12, 12), Size = new Size(logBorder.Width - 24, logBorder.Height - 24), BackColor = Palette.Panel };
            logBorder.Controls.Add(logView);
            logInner = logView.Inner;

            // footer
            Label warn = MkLabel("Medal updates overwrite app.asar. Patch again after updating Medal.", 9.5f, FontStyle.Regular, Color.FromArgb(178, 142, 72), 28, 712, 430);
            warn.Height = 62; content.Controls.Add(warn);
            btnPatch = new FlatButton { Text = "Patch Medal", Location = new Point(W - 291 - 56 - 220, 700), Size = new Size(220, 46), BackColor = Palette.Bg, ForeColor = Palette.AccentFg, Font = Fonts.F(12.5f, FontStyle.Bold), NormalBg = Palette.Accent, HoverBg = Color.FromArgb(236, 196, 112), BorderCol = Palette.Accent };
            btnPatch.Click += delegate { RunPatch(); };
            content.Controls.Add(btnPatch);
        }

        void BuildFeatureRows()
        {
            featuresView.RowStep = 40;
            int y = 44;
            List<PatchDef> ordered = new List<PatchDef>();
            foreach (PatchDef p in Patches.All) if (p.Risky) ordered.Add(p);
            foreach (PatchDef p in Patches.All) if (!p.Risky) ordered.Add(p);
            foreach (PatchDef p in ordered)
            {
                CheckSquare sw = new CheckSquare { Location = new Point(4, y + 7), Checked = p.DefaultOn };
                sw.OnChanged = OnToggleChanged;
                toggles[p.Id] = sw;
                featuresInner.Controls.Add(sw);
                Label name = MkLabel(p.Name, 11f, FontStyle.Bold, p.Risky ? Palette.Warn : Palette.Text, 34, y, 700);
                name.AutoSize = true;
                featuresInner.Controls.Add(name);
                featureTip.SetToolTip(name, p.Desc);
                featureTip.SetToolTip(sw, p.Desc);
                if (p.Risky)
                {
                    Label badge = MkLabel("risky, off by default", 8.5f, FontStyle.Regular, Palette.Danger, 34 + name.PreferredWidth + 10, y + 4, 300);
                    badge.AutoSize = true;
                    featuresInner.Controls.Add(badge);
                }
                Panel sep = new Panel { Location = new Point(34, y + 32), Size = new Size(690, 1), BackColor = Palette.Line };
                featuresInner.Controls.Add(sep);
                y += 40;
            }
            featuresView.LayoutInner();
            featuresView.Offset = 0;
            featuresView.Clamp();
            featuresInner.Top = 0;
            LoadToggles();
        }
        void OnToggleChanged()
        {
            UpdateCount();
            SaveToggles();
        }
        void LoadToggles()
        {
            if (!File.Exists(SettingsFile)) return;
            try
            {
                Dictionary<string, bool> saved = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (string line in File.ReadAllLines(SettingsFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    bool on;
                    if (bool.TryParse(line.Substring(eq + 1), out on)) saved[line.Substring(0, eq)] = on;
                }
                foreach (KeyValuePair<string, CheckSquare> kv in toggles)
                    if (saved.ContainsKey(kv.Key)) kv.Value.Checked = saved[kv.Key];
                UpdateCount();
            }
            catch { }
        }
        void SaveToggles()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, CheckSquare> kv in toggles)
                    lines.Add(kv.Key + "=" + (kv.Value.Checked ? "True" : "False"));
                File.WriteAllLines(SettingsFile, lines.ToArray());
            }
            catch { }
        }
        void UpdateCount()
        {
            if (lblCount == null) return;
            int n = 0;
            foreach (KeyValuePair<string, CheckSquare> kv in toggles) if (kv.Value.Checked) n++;
            lblCount.Text = n + "/" + toggles.Count;
        }

        void AddLog(string type, string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                if (!IsHandleCreated) return;
                try { BeginInvoke(new Action<string, string>(AddLog), type, message); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                return;
            }
            Color fg = Palette.Muted;
            if (type == "Success") fg = Palette.Success;
            else if (type == "Warn") fg = Palette.Warn;
            else if (type == "Error") fg = Palette.Danger;
            else if (type == "Info") fg = Palette.Text;
            PillLabel pill = new PillLabel { Text = message, DotColor = fg, ForeColor = fg, BackColor = Palette.Panel, Location = new Point(0, logInner.Controls.Count == 0 ? 6 : logInner.Controls[logInner.Controls.Count - 1].Bottom + 3) };
            logInner.Controls.Add(pill);
            logLines.Add("[" + type.ToUpperInvariant() + "] " + message);
            logView.LayoutInner();
            logView.Offset = int.MaxValue; logView.Clamp();
        }
        Action<string, string> LogCb { get { return delegate (string t, string m) { AddLog(t, m); }; } }

        bool IsPatched()
        {
            try
            {
                if (Engine.AsarPath == null || !File.Exists(Engine.BackupPath)) return false;
                FileInfo curInfo = new FileInfo(Engine.AsarPath);
                FileInfo bakInfo = new FileInfo(Engine.BackupPath);
                string key = Engine.AsarPath + "|" + curInfo.Length + "|" + curInfo.LastWriteTimeUtc.Ticks + "|" + bakInfo.Length + "|" + bakInfo.LastWriteTimeUtc.Ticks;
                if (key == lastPatchCacheKey) return lastPatchCacheVal;
                string cur = AsarArchive.Sha256File(Engine.AsarPath);
                string bak = AsarArchive.Sha256File(Engine.BackupPath);
                lastPatchCacheKey = key;
                lastPatchCacheVal = cur != bak;
                return lastPatchCacheVal;
            }
            catch { return false; }
        }

        void RefreshStatus()
        {
            if (Engine.AsarPath == null)
            {
                lblVersion.Text = "—"; lblState.Text = "Not found"; lblBackup.Text = "—"; lblRunning.Text = "—";
                if (dotState != null) dotState.ForeColor = Palette.Danger;
                btnPatch.Enabled = false; btnRestore.Enabled = false; btnLaunch.Enabled = false;
                return;
            }
            lblVersion.Text = "v" + Engine.Version; PlaceValueRight(lblVersion);
            bool patched = IsPatched();
            lblState.Text = patched ? "Patched" : "Original"; PlaceValueRight(lblState);
            if (dotState != null) dotState.ForeColor = patched ? Palette.Success : Palette.Muted;
            bool hasBackup = File.Exists(Engine.BackupPath);
            lblBackup.Text = hasBackup ? "Ready" : "None"; PlaceValueRight(lblBackup);
            if (dotBackup != null) dotBackup.ForeColor = hasBackup ? Palette.Success : Palette.Muted;
            bool running = Engine.IsRunning();
            lblRunning.Text = running ? "Running" : "Closed"; PlaceValueRight(lblRunning);
            if (dotRunning != null) dotRunning.ForeColor = running ? Palette.Warn : Palette.Muted;
            btnRestore.Enabled = hasBackup;
            btnLaunch.Enabled = File.Exists(Engine.ExePath);
        }

        void SetBusy(bool busy)
        {
            isBusy = busy;
            btnPatch.Enabled = !busy;
            btnPatch.Text = busy ? "Patching…" : "Patch Medal";
            btnRestore.Enabled = !busy && File.Exists(Engine.BackupPath);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetRoundedRegion();
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (isBusy)
            {
                e.Cancel = true;
                AddLog("Warn", "Please wait for the current operation to finish before closing.");
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (!isBusy && !IsDisposed) RefreshStatus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (statusTimer != null) { statusTimer.Stop(); statusTimer.Dispose(); statusTimer = null; }
            if (featureTip != null) featureTip.Dispose();
            Application.RemoveMessageFilter(this);
            base.OnFormClosed(e);
        }

        void RunPatch()
        {
            List<PatchDef> selected = new List<PatchDef>();
            foreach (PatchDef p in Patches.All) if (toggles.ContainsKey(p.Id) && toggles[p.Id].Checked) selected.Add(p);
            if (selected.Count == 0) { AddLog("Warn", "No features selected."); return; }
            bool autoClose = this.autoClose.Checked;
            string source = File.Exists(Engine.BackupPath) ? Engine.BackupPath : null;
            if (source != null) AddLog("Info", "Rebuilding from backup (" + selected.Count + " patches)...");
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Engine.Patch(selected, LogCb, autoClose, source);
                    AddLog("Info", "Done. Launch Medal to test, and re-run after Medal updates.");
                }
                catch (Exception ex) { AddLog("Error", ex.Message); }
                finally
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try { BeginInvoke(new Action(delegate { SetBusy(false); RefreshStatus(); })); }
                        catch (ObjectDisposedException) { }
                        catch (InvalidOperationException) { }
                    }
                }
            });
        }

        void RunRestore()
        {
            bool ac = autoClose.Checked;
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Engine.Restore(LogCb, ac); }
                catch (Exception ex) { AddLog("Error", ex.Message); }
                finally
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try { BeginInvoke(new Action(delegate { SetBusy(false); RefreshStatus(); })); }
                        catch (ObjectDisposedException) { }
                        catch (InvalidOperationException) { }
                    }
                }
            });
        }

        void OnPathChanged(object sender, EventArgs e)
        {
            if (suppressPathLog) return;
            string p = pathBox.Text.Trim();
            if (p.Length < 4) return;
            if (Engine.Detect(p))
            {
                if (Engine.AsarPath != lastResolvedAsar)
                {
                    lastResolvedAsar = Engine.AsarPath;
                    AddLog("Success", "Medal directory found at '" + Engine.InstallRoot + "'");
                }
                RefreshStatus();
            }
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern int SendMessage(IntPtr hWnd, uint Msg, int wParam, IntPtr lParam);
        void TopDrag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 2, IntPtr.Zero);
            }
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg == 0x020A) // WM_MOUSEWHEEL
            {
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xffff);
                Point pt = Cursor.Position;
                if (featuresView != null && featuresView.RectangleToScreen(featuresView.ClientRectangle).Contains(pt)) { featuresView.ScrollBy(delta); return true; }
                if (logView != null && logView.RectangleToScreen(logView.ClientRectangle).Contains(pt)) { logView.ScrollBy(delta); return true; }
            }
            return false;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            foreach (string a in args)
                if (a == "--selftest") return Engine.SelfTest();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
