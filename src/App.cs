// Taskbit - the taskbar window and the tray reminders.
// Plain WinForms with custom-drawn controls, so it builds with the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Taskbit
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool startHidden = args.Any(a => a == "--tray" || a == "/tray");
            bool welcome = args.Contains("--welcome");
#if SELFTEST
            // Draws the pickers straight into image files: no window, no tray icon, no focus change.
            if (args.Length == 2 && args[0] == "--render") { RenderPickers(args[1]); return; }
#endif

            bool firstInstance;
            Mutex instance = new Mutex(true, "Taskbit.App.Instance", out firstInstance);
            EventWaitHandle showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Taskbit.App.Show");
            if (!firstInstance)
            {
                // Already running (maybe only in the tray): bring that window up instead.
                showSignal.Set();
                return;
            }

            try { SetProcessDPIAware(); } catch { }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => LogError(e.Exception);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(startHidden, welcome, showSignal));
            GC.KeepAlive(instance);
        }

#if SELFTEST
        static void RenderPickers(string dir)
        {
            try { SetProcessDPIAware(); } catch { }
            Ui.Init();
            Directory.CreateDirectory(dir);
            foreach (string lang in new[] { "en", "ar" })
                foreach (bool dark in new[] { false, true })
                {
                    L.Lang = lang;
                    Theme t = new Theme();
                    t.Set(dark);
                    RightToLeft rtl = lang == "ar" ? RightToLeft.Yes : RightToLeft.No;
                    string tag = lang + (dark ? "-dark" : "-light");

                    CalendarView cal = new CalendarView(t, DateTime.Today.AddDays(3), DateTime.Today) { RightToLeft = rtl };
                    cal.HoverCell = 20;
                    TimeView tv = new TimeView(t, "17:30", 9) { RightToLeft = rtl };
                    tv.HoverKey = "h9";
                    foreach (Control c in new Control[] { cal, tv })
                        using (Bitmap b = new Bitmap(c.Width, c.Height))
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            if (c is CalendarView) ((CalendarView)c).Render(g); else ((TimeView)c).Render(g);
                            b.Save(Path.Combine(dir, (c is CalendarView ? "calendar-" : "time-") + tag + ".png"));
                        }
                }
        }
#endif

        /// <summary>Errors go to %USERPROFILE%\.taskbit\error.log instead of a crash dialog.</summary>
        public static void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Store.Dir);
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"), DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ look

    class Theme
    {
        public bool IsDark;
        public Color Bg, Surface, Border, Text, Muted, Accent, AccentHover, OnAccent, AccentSoft, Danger, Hover, Selected;

        public void Set(bool dark)
        {
            IsDark = dark;
            if (dark)
            {
                Bg = Hex("#1B1C20"); Surface = Hex("#24262C"); Border = Hex("#363941"); Text = Hex("#E9EAEC");
                Muted = Hex("#8E939C"); Accent = Hex("#5B8DEF"); AccentHover = Hex("#6E9BF2"); OnAccent = Color.White;
                AccentSoft = Hex("#243250"); Danger = Hex("#F07178"); Hover = Hex("#25272D"); Selected = Hex("#232E45");
            }
            else
            {
                Bg = Hex("#FFFFFF"); Surface = Hex("#F4F5F7"); Border = Hex("#E1E4E9"); Text = Hex("#1D2127");
                Muted = Hex("#868C96"); Accent = Hex("#2563EB"); AccentHover = Hex("#1D4FD8"); OnAccent = Color.White;
                AccentSoft = Hex("#E8F0FE"); Danger = Hex("#D63A3A"); Hover = Hex("#F5F7FA"); Selected = Hex("#EDF3FE");
            }
        }

        static Color Hex(string h) { return ColorTranslator.FromHtml(h); }

        public static bool WindowsIsDark()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                return v is int && (int)v == 0;
            }
            catch { return false; }
        }
    }

    static class Ui
    {
        public static float S = 1f;
        public static int P(float v) { return (int)Math.Round(v * S); }

        public static Font Base, Input, Title, Heading, Big, Small, Group, Icon, IconSmall, IconBig, Strike;

        public static void Init()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
            Base = new Font("Segoe UI", 10f);
            Input = new Font("Segoe UI", 10.5f);
            Title = new Font("Segoe UI Semibold", 16f);
            Small = new Font("Segoe UI", 9f);
            Group = new Font("Segoe UI Semibold", 8.5f);
            Strike = new Font("Segoe UI", 10f, FontStyle.Strikeout);
            // Segoe MDL2 Assets ships with Windows 10 and 11.
            Icon = new Font("Segoe MDL2 Assets", 10f);
            IconSmall = new Font("Segoe MDL2 Assets", 7f);
            IconBig = new Font("Segoe MDL2 Assets", 26f);
            Heading = new Font("Segoe UI Semibold", 11f);
            Big = new Font("Segoe UI Semibold", 22f);
        }

        public const string GlyphAdd = "", GlyphCheck = "", GlyphCalendar = "", GlyphClock = "",
            GlyphPin = "", GlyphGlobe = "", GlyphDone = "";
        public const string GlyphLeft = "\uE76B", GlyphRight = "\uE76C", GlyphList = "\uEA37";

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (SolidBrush b = new SolidBrush(c))
            using (GraphicsPath p = Round(r, radius)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Color c, RectangleF r, float radius, float width)
        {
            using (Pen pen = new Pen(c, width))
            using (GraphicsPath p = Round(r, radius)) g.DrawPath(pen, p);
        }

        /// <summary>Single-line text flags. Alignment is literal (Left means the left edge) in both directions.</summary>
        public static TextFormatFlags Text(bool rtl, TextFormatFlags align)
        {
            TextFormatFlags f = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | align;
            if (rtl) f |= TextFormatFlags.RightToLeft;
            return f;
        }

        public const TextFormatFlags Centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    }

    /// <summary>Base for the custom-drawn controls: double-buffered, theme-aware, mirrors itself for Arabic.</summary>
    class Painted : Control
    {
        protected Theme T;
        public Painted(Theme t)
        {
            T = t;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected bool Rtl { get { return RightToLeft == RightToLeft.Yes; } }
        /// <summary>Left edge of a box placed x pixels from the start side.</summary>
        protected int X(int x, int w) { return Rtl ? Width - x - w : x; }
        protected Color ParentBack { get { return Parent != null ? Parent.BackColor : T.Bg; } }
    }

    /// <summary>A rounded pill button: optional icon, optional label, can be "selected" or the primary action.</summary>
    class Chip : Painted
    {
        public string Glyph;
        public bool Selected, Primary;
        bool hover;

        public Chip(Theme t, string glyph) : base(t)
        {
            Glyph = glyph;
            SetStyle(ControlStyles.Selectable, false);
            Cursor = Cursors.Hand;
            Font = Ui.Small;
            Margin = new Padding(0, 0, Ui.P(6), 0);
        }

        public void Fit()
        {
            int pad = Ui.P(string.IsNullOrEmpty(Text) ? 8 : 12);
            int tw = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, Ui.Centered).Width;
            int gw = string.IsNullOrEmpty(Glyph) ? 0 : Ui.P(16);
            int gap = tw > 0 && gw > 0 ? Ui.P(6) : 0;
            Size = new Size(pad * 2 + tw + gw + gap, Ui.P(30));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(ParentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Height / 2f;
            Color fg;
            if (Primary) { Ui.FillRound(g, hover ? T.AccentHover : T.Accent, r, rad); fg = T.OnAccent; }
            else if (Selected) { Ui.FillRound(g, T.AccentSoft, r, rad); fg = T.Accent; }
            else
            {
                Ui.FillRound(g, hover ? T.Hover : ParentBack, r, rad);
                Ui.DrawRound(g, T.Border, r, rad, 1f);
                fg = hover ? T.Text : T.Muted;
            }

            bool hasText = !string.IsNullOrEmpty(Text);
            int pad = Ui.P(hasText ? 12 : 8);
            int gw = string.IsNullOrEmpty(Glyph) ? 0 : Ui.P(16);
            int gap = hasText && gw > 0 ? Ui.P(6) : 0;
            if (gw > 0) TextRenderer.DrawText(g, Glyph, Ui.Icon, new Rectangle(X(pad, gw), 0, gw, Height), fg, Ui.Centered);
            if (hasText)
            {
                int tw = Width - pad * 2 - gw - gap;
                TextRenderer.DrawText(g, Text, Font, new Rectangle(X(pad + gw + gap, tw), 0, tw, Height), fg, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));
            }
        }
    }

    /// <summary>Big day name, the date under it, and a pill with what is left today.</summary>
    class HeaderView : Painted
    {
        public string Title = "", Sub = "", Badge = "";
        public bool BadgeDone;
        public HeaderView(Theme t) : base(t) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int side = Ui.P(18);

            Size bs = TextRenderer.MeasureText(Badge, Ui.Small, Size.Empty, Ui.Centered);
            int bw = bs.Width + Ui.P(20), bh = Ui.P(24);
            Rectangle br = new Rectangle(X(Width - side - bw, bw), Ui.P(26), bw, bh);
            if (Badge.Length > 0)
            {
                Ui.FillRound(g, BadgeDone ? T.Surface : T.AccentSoft, br, bh / 2f);
                TextRenderer.DrawText(g, Badge, Ui.Small, br, BadgeDone ? T.Muted : T.Accent, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));
            }

            int tw = Width - side * 2 - bw - Ui.P(8);
            TextFormatFlags align = Rtl ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(g, Title, Ui.Title, new Rectangle(X(side, tw), Ui.P(12), tw, Ui.P(32)), T.Text, Ui.Text(Rtl, align | TextFormatFlags.EndEllipsis));
            TextRenderer.DrawText(g, Sub, Ui.Small, new Rectangle(X(side, tw), Ui.P(44), tw, Ui.P(18)), T.Muted, Ui.Text(Rtl, align | TextFormatFlags.EndEllipsis));
        }
    }

    /// <summary>The rounded text field for new tasks.</summary>
    class InputBox : Painted
    {
        public readonly TextBox Box;
        bool focused;

        public InputBox(Theme t) : base(t)
        {
            Box = new TextBox { BorderStyle = BorderStyle.None, Font = Ui.Input };
            Box.GotFocus += (s, e) => { focused = true; Restyle(); };
            Box.LostFocus += (s, e) => { focused = false; Restyle(); };
            Controls.Add(Box);
            Cursor = Cursors.IBeam;
            Restyle();
        }

        public void Restyle()
        {
            Box.BackColor = focused ? T.Bg : T.Surface;
            Box.ForeColor = T.Text;
            Invalidate();
        }

        protected override void OnClick(EventArgs e) { Box.Focus(); base.OnClick(e); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Box.PreferredHeight;
            Box.Bounds = new Rectangle(Ui.P(14), (Height - h) / 2, Math.Max(10, Width - Ui.P(28)), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(ParentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Ui.FillRound(g, focused ? T.Bg : T.Surface, r, Ui.P(10));
            Ui.DrawRound(g, focused ? T.Accent : T.Border, r, Ui.P(10), focused ? 1.5f * Ui.S : 1f);
        }
    }

    class Row
    {
        public bool IsHeader;
        public string Text;     // header text
        public TaskItem Task;   // task row
        public string Meta;     // time or date on the far side
        public bool Overdue;
        public int Y, H;
    }

    /// <summary>The task list: group headers, round check circles, hover, inline rename, smooth wheel scrolling.</summary>
    class TaskList : Painted
    {
        List<Row> rows = new List<Row>();
        int scroll, contentH, hover = -1;
        bool hoverCheck;
        public string SelectedId;
        TextBox editor;
        Row editing;

        public event Action<TaskItem> ToggleRequested;
        public event Action<TaskItem, string> RenameRequested;
        public event Action<TaskItem> DeleteRequested;
        public event Action<TaskItem, Point> MenuRequested;

        public TaskList(Theme t) : base(t)
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Font = Ui.Base;
        }

        int Pad { get { return Ui.P(10); } }
        int TitleLeft { get { return Ui.P(52); } }
        int SideRight { get { return Ui.P(22); } }

        public void SetRows(List<Row> newRows)
        {
            EndEdit(false);
            rows = newRows;
            int y = Ui.P(2);
            bool first = true;
            foreach (Row r in rows)
            {
                if (r.IsHeader && !first) y += Ui.P(10);
                r.Y = y;
                r.H = r.IsHeader ? Ui.P(28) : Ui.P(40);
                y += r.H;
                first = false;
            }
            contentH = y + Ui.P(10);
            ClampScroll();
            hover = -1;
            Invalidate();
        }

        void ClampScroll() { scroll = Math.Max(0, Math.Min(scroll, contentH - Height)); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            EndEdit(true);
            ClampScroll();
        }

        int HitRow(Point p)
        {
            int y = p.Y + scroll;
            for (int i = 0; i < rows.Count; i++)
                if (y >= rows[i].Y && y < rows[i].Y + rows[i].H) return rows[i].IsHeader ? -1 : i;
            return -1;
        }

        Rectangle CheckRect(Row r)
        {
            int s = Ui.P(18);
            return new Rectangle(X(Ui.P(22), s), r.Y - scroll + (r.H - s) / 2, s, s);
        }

        Rectangle CheckHit(Row r)
        {
            Rectangle c = CheckRect(r);
            c.Inflate(Ui.P(10), Ui.P(10));
            return c;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (!rows.Any(r => !r.IsHeader))
            {
                int cy = Math.Max(Ui.P(40), Height / 2 - Ui.P(60));
                TextRenderer.DrawText(g, Ui.GlyphDone, Ui.IconBig, new Rectangle(0, cy, Width, Ui.P(48)), T.Border, Ui.Centered);
                TextRenderer.DrawText(g, L.T("EmptyTitle"), Ui.Base, new Rectangle(0, cy + Ui.P(56), Width, Ui.P(24)), T.Text, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));
                TextRenderer.DrawText(g, L.T("EmptyHint"), Ui.Small, new Rectangle(0, cy + Ui.P(80), Width, Ui.P(20)), T.Muted, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));
                return;
            }

            TextFormatFlags start = Rtl ? TextFormatFlags.Right : TextFormatFlags.Left;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                int top = r.Y - scroll;
                if (top + r.H < 0 || top > Height) continue;

                if (r.IsHeader)
                {
                    int w = Width - Ui.P(22) - SideRight;
                    TextRenderer.DrawText(g, r.Text, Ui.Group, new Rectangle(X(Ui.P(22), w), top, w, r.H),
                        r.Overdue ? T.Danger : T.Muted, Ui.Text(Rtl, start));
                    continue;
                }

                bool selected = r.Task.id == SelectedId && Focused;
                RectangleF bg = new RectangleF(Pad, top + Ui.P(1), Width - Pad * 2, r.H - Ui.P(2));
                if (selected) Ui.FillRound(g, T.Selected, bg, Ui.P(8));
                else if (i == hover) Ui.FillRound(g, T.Hover, bg, Ui.P(8));

                Rectangle cr = CheckRect(r);
                if (r.Task.done)
                {
                    Ui.FillRound(g, T.Accent, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), cr.Width / 2f);
                    TextRenderer.DrawText(g, Ui.GlyphCheck, Ui.IconSmall, cr, T.OnAccent, Ui.Centered);
                }
                else
                {
                    bool hot = i == hover && hoverCheck;
                    if (hot) Ui.FillRound(g, T.AccentSoft, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), cr.Width / 2f);
                    using (Pen p = new Pen(hot ? T.Accent : (r.Overdue ? T.Danger : T.Muted), 1.6f * Ui.S))
                        g.DrawEllipse(p, cr.X + 0.8f, cr.Y + 0.8f, cr.Width - 1.6f, cr.Height - 1.6f);
                    if (hot) TextRenderer.DrawText(g, Ui.GlyphCheck, Ui.IconSmall, cr, T.Accent, Ui.Centered);
                }

                int metaW = string.IsNullOrEmpty(r.Meta) ? 0 : TextRenderer.MeasureText(r.Meta, Ui.Small, Size.Empty, Ui.Centered).Width;
                if (metaW > 0)
                    TextRenderer.DrawText(g, r.Meta, Ui.Small, new Rectangle(X(Width - SideRight - metaW, metaW), top, metaW, r.H),
                        r.Overdue ? T.Danger : T.Muted, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));

                int tw = Math.Max(0, Width - TitleLeft - SideRight - metaW - Ui.P(10));
                TextRenderer.DrawText(g, r.Task.title, r.Task.done ? Ui.Strike : Ui.Base, new Rectangle(X(TitleLeft, tw), top, tw, r.H),
                    r.Task.done ? T.Muted : T.Text, Ui.Text(Rtl, start | TextFormatFlags.EndEllipsis));
            }

            if (contentH > Height)
            {
                int th = Math.Max(Ui.P(32), Height * Height / contentH);
                int ty = (Height - th) * scroll / Math.Max(1, contentH - Height);
                Ui.FillRound(g, T.Border, new RectangleF(X(Width - Ui.P(6), Ui.P(3)), ty + Ui.P(2), Ui.P(3), th - Ui.P(4)), Ui.P(2));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitRow(e.Location);
            bool hc = h >= 0 && CheckHit(rows[h]).Contains(e.Location);
            if (h != hover || hc != hoverCheck) { hover = h; hoverCheck = hc; Invalidate(); }
            Cursor = hc ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1; hoverCheck = false; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int h = HitRow(e.Location);
            if (h < 0) { base.OnMouseDown(e); return; }
            Row r = rows[h];
            SelectedId = r.Task.id;
            Invalidate();
            bool onCheck = CheckHit(r).Contains(e.Location);
            if (e.Button == MouseButtons.Left && e.Clicks == 1 && onCheck)
            {
                if (ToggleRequested != null) ToggleRequested(r.Task);
            }
            else if (e.Button == MouseButtons.Left && e.Clicks == 2 && !onCheck)
            {
                BeginEdit(r);
            }
            else if (e.Button == MouseButtons.Right && MenuRequested != null)
            {
                MenuRequested(r.Task, e.Location);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            EndEdit(true);
            scroll -= e.Delta * Ui.P(40) / 120;
            ClampScroll();
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        TaskItem Selected()
        {
            Row r = rows.FirstOrDefault(x => !x.IsHeader && x.Task.id == SelectedId);
            return r == null ? null : r.Task;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            TaskItem t = Selected();
            List<Row> tasks = rows.Where(r => !r.IsHeader).ToList();
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int i = tasks.FindIndex(r => r.Task.id == SelectedId);
                i = Math.Max(0, Math.Min(tasks.Count - 1, i + (e.KeyCode == Keys.Down ? 1 : -1)));
                if (tasks.Count > 0) { SelectedId = tasks[i].Task.id; EnsureVisible(tasks[i]); Invalidate(); }
                e.Handled = true;
            }
            else if (t != null && e.KeyCode == Keys.Delete && DeleteRequested != null) DeleteRequested(t);
            else if (t != null && e.KeyCode == Keys.Space && ToggleRequested != null) ToggleRequested(t);
            else if (e.KeyCode == Keys.F2) BeginEditSelected();
            base.OnKeyDown(e);
        }

        void EnsureVisible(Row r)
        {
            if (r.Y - Ui.P(30) < scroll) scroll = r.Y - Ui.P(30);
            else if (r.Y + r.H > scroll + Height) scroll = r.Y + r.H - Height + Ui.P(6);
            ClampScroll();
        }

        public void BeginEditSelected()
        {
            Row r = rows.FirstOrDefault(x => !x.IsHeader && x.Task.id == SelectedId);
            if (r != null) BeginEdit(r);
        }

        void BeginEdit(Row r)
        {
            EndEdit(false);
            if (editor == null)
            {
                editor = new TextBox { BorderStyle = BorderStyle.None, Font = Ui.Base, Visible = false };
                editor.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndEdit(true); Focus(); }
                    else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(false); Focus(); }
                };
                editor.LostFocus += (s, e) => EndEdit(true);
                Controls.Add(editor);
            }
            EnsureVisible(r);
            editing = r;
            editor.BackColor = T.Selected;
            editor.ForeColor = T.Text;
            editor.RightToLeft = RightToLeft;
            editor.Text = r.Task.title;
            int w = Width - TitleLeft - SideRight;
            int h = editor.PreferredHeight;
            editor.Bounds = new Rectangle(X(TitleLeft, w), r.Y - scroll + (r.H - h) / 2, w, h);
            SelectedId = r.Task.id;
            Invalidate();
            editor.Visible = true;
            editor.Focus();
            editor.SelectAll();
        }

        void EndEdit(bool commit)
        {
            if (editing == null) return;
            Row r = editing;
            editing = null;
            string text = editor.Text.Trim();
            editor.Visible = false;
            if (commit && text.Length > 0 && text != r.Task.title && RenameRequested != null) RenameRequested(r.Task, text);
        }
    }

    /// <summary>Menu colours that follow the theme.</summary>
    class MenuColors : ProfessionalColorTable
    {
        readonly Theme T;
        public MenuColors(Theme t) { T = t; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return T.Bg; } }
        public override Color ImageMarginGradientBegin { get { return T.Bg; } }
        public override Color ImageMarginGradientMiddle { get { return T.Bg; } }
        public override Color ImageMarginGradientEnd { get { return T.Bg; } }
        public override Color MenuBorder { get { return T.Border; } }
        public override Color MenuItemBorder { get { return T.Selected; } }
        public override Color MenuItemSelected { get { return T.Selected; } }
        public override Color MenuItemSelectedGradientBegin { get { return T.Selected; } }
        public override Color MenuItemSelectedGradientEnd { get { return T.Selected; } }
        public override Color MenuItemPressedGradientBegin { get { return T.Selected; } }
        public override Color MenuItemPressedGradientEnd { get { return T.Selected; } }
        public override Color SeparatorDark { get { return T.Border; } }
        public override Color SeparatorLight { get { return T.Bg; } }
        public override Color CheckBackground { get { return T.AccentSoft; } }
        public override Color CheckSelectedBackground { get { return T.AccentSoft; } }
        public override Color CheckPressedBackground { get { return T.AccentSoft; } }
    }

    static class Cultures
    {
        public static CultureInfo Display()
        {
            CultureInfo ci = (CultureInfo)(L.Rtl ? new CultureInfo("ar-SY") : new CultureInfo("en-GB")).Clone();
            ci.DateTimeFormat.Calendar = new GregorianCalendar();
            return ci;
        }
    }

    /// <summary>Custom month calendar: round day cells, today ring, accent selection, month arrows.</summary>
    class CalendarView : Painted
    {
        public DateTime Month, Selected, MinDate;
        public event Action<DateTime> Picked;
        public int HoverCell = -1, HoverNav; // HoverNav: -1 previous, 1 next

        public CalendarView(Theme t, DateTime selected, DateTime minDate) : base(t)
        {
            SetStyle(ControlStyles.Selectable, true);
            Selected = selected.Date;
            MinDate = minDate.Date;
            Month = new DateTime(Selected.Year, Selected.Month, 1);
            Size = new Size(Ui.P(292), Ui.P(318));
        }

        CultureInfo Ci { get { return Cultures.Display(); } }
        int CellW { get { return (Width - Ui.P(28)) / 7; } }
        int CellH { get { return Ui.P(38); } }
        int GridTop { get { return Ui.P(88); } }

        DateTime GridStart
        {
            get
            {
                int off = ((int)Month.DayOfWeek - (int)Ci.DateTimeFormat.FirstDayOfWeek + 7) % 7;
                return Month.AddDays(-off);
            }
        }

        Rectangle Cell(int i) { int cw = CellW; return new Rectangle(X(Ui.P(14) + (i % 7) * cw, cw), GridTop + (i / 7) * CellH, cw, CellH); }
        Rectangle PrevRect { get { int s = Ui.P(32); return new Rectangle(X(Width - Ui.P(14) - s * 2 - Ui.P(4), s), Ui.P(14), s, s); } }
        Rectangle NextRect { get { int s = Ui.P(32); return new Rectangle(X(Width - Ui.P(14) - s, s), Ui.P(14), s, s); } }
        bool CanGoBack { get { return Month > new DateTime(MinDate.Year, MinDate.Month, 1); } }

        public void ShiftMonth(int delta)
        {
            if (delta < 0 && !CanGoBack) return;
            Month = Month.AddMonths(delta);
            Invalidate();
        }

        public void Render(Graphics g) { OnPaint(new PaintEventArgs(g, ClientRectangle)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            CultureInfo ci = Ci;
            TextFormatFlags start = Rtl ? TextFormatFlags.Right : TextFormatFlags.Left;

            // header: month and year, then the two arrows
            int titleW = Width - Ui.P(28) - Ui.P(72);
            TextRenderer.DrawText(g, Month.ToString("MMMM yyyy", ci), Ui.Heading, new Rectangle(X(Ui.P(18), titleW), Ui.P(14), titleW, Ui.P(32)), T.Text, Ui.Text(Rtl, start));
            DrawNav(g, PrevRect, Rtl ? "" : "", HoverNav == -1, CanGoBack);
            DrawNav(g, NextRect, Rtl ? "" : "", HoverNav == 1, true);

            // weekday initials
            for (int c = 0; c < 7; c++)
            {
                DayOfWeek dow = (DayOfWeek)(((int)ci.DateTimeFormat.FirstDayOfWeek + c) % 7);
                string name = L.Rtl ? ci.DateTimeFormat.GetShortestDayName(dow) : ci.DateTimeFormat.GetAbbreviatedDayName(dow).Substring(0, 2);
                Rectangle r = Cell(c);
                TextRenderer.DrawText(g, name, Ui.Group, new Rectangle(r.X, Ui.P(56), r.Width, Ui.P(24)), T.Muted, Ui.Centered);
            }

            DateTime first = GridStart, today = DateTime.Today;
            for (int i = 0; i < 42; i++)
            {
                DateTime d = first.AddDays(i);
                Rectangle r = Cell(i);
                int s = Math.Min(r.Width, r.Height) - Ui.P(4);
                RectangleF dot = new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s);
                bool inMonth = d.Month == Month.Month;
                bool disabled = d < MinDate;
                bool selected = d == Selected;

                Color fg = disabled ? T.Border : (inMonth ? T.Text : T.Muted);
                if (selected)
                {
                    Ui.FillRound(g, T.Accent, dot, s / 2f);
                    fg = T.OnAccent;
                }
                else
                {
                    if (i == HoverCell && !disabled) Ui.FillRound(g, T.Surface, dot, s / 2f);
                    if (d == today)
                    {
                        using (Pen p = new Pen(T.Accent, 1.5f * Ui.S)) g.DrawEllipse(p, dot.X + 1, dot.Y + 1, dot.Width - 2, dot.Height - 2);
                        fg = T.Accent;
                    }
                }
                TextRenderer.DrawText(g, d.Day.ToString(CultureInfo.InvariantCulture), d == today || selected ? Ui.Group : Ui.Small, r, fg, Ui.Centered);
            }
        }

        void DrawNav(Graphics g, Rectangle r, string glyph, bool hover, bool enabled)
        {
            if (hover && enabled) Ui.FillRound(g, T.Surface, r, r.Width / 2f);
            TextRenderer.DrawText(g, glyph, Ui.IconSmall, r, enabled ? T.Text : T.Border, Ui.Centered);
        }

        int HitCell(Point p)
        {
            for (int i = 0; i < 42; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitCell(e.Location);
            int n = PrevRect.Contains(e.Location) ? -1 : NextRect.Contains(e.Location) ? 1 : 0;
            if (h != HoverCell || n != HoverNav) { HoverCell = h; HoverNav = n; Invalidate(); }
            bool clickable = n != 0 || (h >= 0 && GridStart.AddDays(h) >= MinDate);
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { HoverCell = -1; HoverNav = 0; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (PrevRect.Contains(e.Location)) { ShiftMonth(-1); return; }
            if (NextRect.Contains(e.Location)) { ShiftMonth(1); return; }
            int h = HitCell(e.Location);
            if (h < 0) return;
            DateTime d = GridStart.AddDays(h);
            if (d < MinDate) return;
            Selected = d;
            Invalidate();
            if (Picked != null) Picked(d);
        }

        protected override void OnMouseWheel(MouseEventArgs e) { ShiftMonth(e.Delta > 0 ? -1 : 1); base.OnMouseWheel(e); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = 0;
            if (e.KeyCode == Keys.Left) step = Rtl ? 1 : -1;
            else if (e.KeyCode == Keys.Right) step = Rtl ? -1 : 1;
            else if (e.KeyCode == Keys.Up) step = -7;
            else if (e.KeyCode == Keys.Down) step = 7;
            else if (e.KeyCode == Keys.PageUp) { ShiftMonth(-1); return; }
            else if (e.KeyCode == Keys.PageDown) { ShiftMonth(1); return; }
            else if (e.KeyCode == Keys.Enter) { if (Picked != null) Picked(Selected); return; }
            if (step != 0)
            {
                DateTime d = Selected.AddDays(step);
                if (d >= MinDate) { Selected = d; Month = new DateTime(d.Year, d.Month, 1); Invalidate(); }
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
    }

    /// <summary>Custom time picker: big readout, 24 hour pills, quarter-hour pills, clear and set buttons.</summary>
    class TimeView : Painted
    {
        public int Hour, Minute;
        public event Action<string> Picked; // HH:mm, or null for "no reminder"
        public string HoverKey;

        public TimeView(Theme t, string current, int defaultHour) : base(t)
        {
            SetStyle(ControlStyles.Selectable, true);
            string v;
            if (current != null && Dates.TryParseTime(current, out v))
            {
                Hour = int.Parse(v.Substring(0, 2));
                Minute = int.Parse(v.Substring(3, 2));
            }
            else { Hour = defaultHour; Minute = 0; }
            Size = new Size(Ui.P(292), Ui.P(352));
        }

        public string Value { get { return Hour.ToString("00") + ":" + Minute.ToString("00"); } }

        int HoursTop { get { return Ui.P(92); } }
        int PillH { get { return Ui.P(34); } }
        int MinutesTop { get { return HoursTop + PillH * 4 + Ui.P(14); } }
        int FooterTop { get { return MinutesTop + PillH + Ui.P(18); } }

        Rectangle HourRect(int h) { int cw = (Width - Ui.P(28)) / 6; return new Rectangle(X(Ui.P(14) + (h % 6) * cw, cw), HoursTop + (h / 6) * PillH, cw, PillH); }
        Rectangle MinuteRect(int i) { int cw = (Width - Ui.P(28)) / 4; return new Rectangle(X(Ui.P(14) + i * cw, cw), MinutesTop, cw, PillH); }

        Rectangle SetRect
        {
            get
            {
                int w = Math.Max(Ui.P(96), TextRenderer.MeasureText(L.T("SetTime"), Ui.Small).Width + Ui.P(32));
                return new Rectangle(X(Width - Ui.P(14) - w, w), FooterTop, w, Ui.P(34));
            }
        }

        Rectangle NoneRect
        {
            get
            {
                int w = TextRenderer.MeasureText(L.T("NoTime"), Ui.Small).Width + Ui.P(28);
                return new Rectangle(X(Ui.P(14), w), FooterTop, w, Ui.P(34));
            }
        }

        public void Render(Graphics g) { OnPaint(new PaintEventArgs(g, ClientRectangle)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            TextFormatFlags start = Rtl ? TextFormatFlags.Right : TextFormatFlags.Left;
            int w = Width - Ui.P(36);

            TextRenderer.DrawText(g, L.T("TimeTip"), Ui.Group, new Rectangle(X(Ui.P(18), w), Ui.P(14), w, Ui.P(20)), T.Muted, Ui.Text(Rtl, start));
            TextRenderer.DrawText(g, Value, Ui.Big, new Rectangle(X(Ui.P(16), w), Ui.P(34), w, Ui.P(48)), T.Text, Ui.Text(false, start));

            for (int h = 0; h < 24; h++)
                Pill(g, HourRect(h), h.ToString("00"), h == Hour, HoverKey == "h" + h);
            int[] mins = { 0, 15, 30, 45 };
            for (int i = 0; i < 4; i++)
                Pill(g, MinuteRect(i), ":" + mins[i].ToString("00"), mins[i] == Minute, HoverKey == "m" + i);

            Rectangle none = NoneRect;
            if (HoverKey == "none") Ui.FillRound(g, T.Surface, none, none.Height / 2f);
            TextRenderer.DrawText(g, L.T("NoTime"), Ui.Small, none, T.Muted, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));

            Rectangle set = SetRect;
            Ui.FillRound(g, HoverKey == "set" ? T.AccentHover : T.Accent, set, set.Height / 2f);
            TextRenderer.DrawText(g, L.T("SetTime"), Ui.Small, set, T.OnAccent, Ui.Centered | (Rtl ? TextFormatFlags.RightToLeft : 0));
        }

        void Pill(Graphics g, Rectangle r, string text, bool selected, bool hover)
        {
            RectangleF p = new RectangleF(r.X + Ui.P(2), r.Y + Ui.P(2), r.Width - Ui.P(4), r.Height - Ui.P(4));
            if (selected) Ui.FillRound(g, T.Accent, p, p.Height / 2f);
            else if (hover) Ui.FillRound(g, T.Surface, p, p.Height / 2f);
            TextRenderer.DrawText(g, text, selected ? Ui.Group : Ui.Small, r, selected ? T.OnAccent : T.Text, Ui.Centered);
        }

        string Hit(Point p)
        {
            for (int h = 0; h < 24; h++) if (HourRect(h).Contains(p)) return "h" + h;
            for (int i = 0; i < 4; i++) if (MinuteRect(i).Contains(p)) return "m" + i;
            if (SetRect.Contains(p)) return "set";
            if (NoneRect.Contains(p)) return "none";
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string k = Hit(e.Location);
            if (k != HoverKey) { HoverKey = k; Invalidate(); }
            Cursor = k != null ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { HoverKey = null; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            string k = Hit(e.Location);
            if (k == null) return;
            if (k == "set") { Commit(); return; }
            if (k == "none") { if (Picked != null) Picked(null); return; }
            if (k[0] == 'h') Hour = int.Parse(k.Substring(1));
            else Minute = int.Parse(k.Substring(1)) * 15;
            Invalidate();
            if (e.Clicks == 2) Commit(); // double-click a pill to set it straight away
        }

        public void Commit() { if (Picked != null) Picked(Value); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) Hour = (Hour + 23) % 24;
            else if (e.KeyCode == Keys.Down) Hour = (Hour + 1) % 24;
            else if (e.KeyCode == Keys.Left) Minute = (Minute + (Rtl ? 15 : 45)) % 60;
            else if (e.KeyCode == Keys.Right) Minute = (Minute + (Rtl ? 45 : 15)) % 60;
            else if (e.KeyCode == Keys.Enter) { Commit(); return; }
            else if (e.KeyCode == Keys.Delete) { if (Picked != null) Picked(null); return; }
            else { base.OnKeyDown(e); return; }
            Minute = Minute / 15 * 15;
            Invalidate();
            e.Handled = true;
        }
    }

    /// <summary>A borderless pop-up under a chip (date or time). Closes on Esc or when it loses focus.</summary>
    class PopupForm : Form
    {
        public PopupForm(Theme t, Control content)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = t.Border;
            Padding = new Padding(1);
            KeyPreview = true;
            ClientSize = new Size(content.Width + 2, content.Height + 2);
            content.Dock = DockStyle.Fill;
            Controls.Add(content);
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Rounded corners on Windows 11 (ignored on Windows 10).
            int round = 2;
            try { DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
#if !SELFTEST
            // (The self-test runs without focus, so there the pop-up must not close on its own.)
            if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
#endif
        }

        /// <summary>Opens under the anchor, aligned to its start edge, kept on screen.</summary>
        public void ShowUnder(Form owner, Control anchor, bool rtl)
        {
            Point p = anchor.PointToScreen(new Point(0, anchor.Height + Ui.P(4)));
            if (rtl) p.X = p.X + anchor.Width - Width;
            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            p.X = Math.Max(wa.Left, Math.Min(p.X, wa.Right - Width));
            if (p.Y + Height > wa.Bottom) p.Y = anchor.PointToScreen(Point.Empty).Y - Height - Ui.P(4);
            Location = p;
            Show(owner);
            if (!IsDisposed) Activate();
        }
    }

    // ------------------------------------------------------------------ window

    class MainForm : Form
    {
        readonly Theme T = new Theme();
        Config config;
        TaskData data = new TaskData();
        DateTime lastWrite = DateTime.MinValue;
        DateTime lastDay = DateTime.Today;
        DateTime selDay = DateTime.Today;
        /// <summary>The one day the list shows (today when Taskbit starts), or null for every open task grouped by day.</summary>
        DateTime? viewDay = DateTime.Today;
        string selTime;
        bool allowShow, reallyExit, toldAboutTray;

        HeaderView header;
        Panel inputArea, chipRow, viewRow, footer;
        InputBox input;
        FlowLayoutPanel dayChips, viewChips, footerChips;
        Chip chipToday, chipTomorrow, chipDate, chipTime, chipAdd, chipDone, chipTop, chipLang;
        Chip chipPrev, chipViewDay, chipNext, chipAll;
        TaskList list;
        ToolTip tips;
        NotifyIcon tray;
        ContextMenuStrip itemMenu, trayMenu;
        ToolStripMenuItem miDone, miToday, miTomorrow, miEdit, miDelete;
        ToolStripMenuItem miOpen, miLang, miLangAr, miLangEn, miTheme, miThemeSystem, miThemeLight, miThemeDark, miExit;
        TaskItem menuTask;
        System.Windows.Forms.Timer timer;

        public MainForm(bool startHidden, bool welcome, EventWaitHandle showSignal)
        {
            allowShow = !startHidden;
            // A tray app: no taskbar button, no minimize. It opens from the icon by the clock
            // and tucks itself away when you click somewhere else.
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            config = Store.LoadConfig();
            L.Lang = config.lang;
            Ui.Init();
            T.Set(WantDark());

            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Base;
            Text = "Taskbit";
            ClientSize = new Size(Ui.P(380), Ui.P(600));
            MinimumSize = new Size(Ui.P(320), Ui.P(400));
            StartPosition = FormStartPosition.Manual;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Ui.P(12), wa.Bottom - Height - Ui.P(12));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            TopMost = config.onTop;

            BuildUi();
            ApplyLanguage();
            ApplyTheme();
            ReloadIfChanged(true);

            if (welcome)
            {
                System.Windows.Forms.Timer once = new System.Windows.Forms.Timer { Interval = 1200 };
                once.Tick += (s, e) => { once.Stop(); tray.ShowBalloonTip(8000, "Taskbit", L.T("Welcome"), ToolTipIcon.Info); };
                once.Start();
            }

            timer = new System.Windows.Forms.Timer { Interval = 1500 };
            timer.Tick += (s, e) => OnTick();
            timer.Start();

            SystemEvents.UserPreferenceChanged += OnSystemPrefs;

            Thread waiter = new Thread(() =>
            {
                while (true)
                {
                    showSignal.WaitOne();
                    try { BeginInvoke(new Action(ShowWindow)); } catch { }
                }
            });
            waiter.IsBackground = true;
            waiter.Start();

            // "taskbit-cli quit" and the installer use this to close Taskbit properly,
            // so its tray icon goes away instead of being left behind.
            EventWaitHandle quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Taskbit.App.Quit");
            Thread quitter = new Thread(() =>
            {
                quitSignal.WaitOne();
                try { BeginInvoke(new Action(() => { reallyExit = true; Close(); })); } catch { }
            });
            quitter.IsBackground = true;
            quitter.Start();
        }

        bool WantDark()
        {
            if (config.theme == "dark") return true;
            if (config.theme == "light") return false;
            return Theme.WindowsIsDark();
        }

        // ---------- building ----------

        void BuildUi()
        {
            tips = new ToolTip();

            header = new HeaderView(T) { Dock = DockStyle.Top, Height = Ui.P(70) };

            inputArea = new Panel { Dock = DockStyle.Top, Height = Ui.P(102), Padding = new Padding(Ui.P(14), Ui.P(2), Ui.P(14), Ui.P(12)) };
            input = new InputBox(T) { Dock = DockStyle.Top, Height = Ui.P(44) };
            input.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTask(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; input.Box.Clear(); }
            };
            input.Box.HandleCreated += (s, e) => SetCue();

            chipRow = new Panel { Dock = DockStyle.Bottom, Height = Ui.P(32) };
            dayChips = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = Padding.Empty, Margin = Padding.Empty };
            chipToday = new Chip(T, null);
            chipTomorrow = new Chip(T, null);
            chipDate = new Chip(T, Ui.GlyphCalendar);
            chipTime = new Chip(T, Ui.GlyphClock);
            chipAdd = new Chip(T, Ui.GlyphAdd) { Primary = true, Margin = Padding.Empty };
            chipToday.Click += (s, e) => { selDay = DateTime.Today; UpdateChips(); input.Box.Focus(); };
            chipTomorrow.Click += (s, e) => { selDay = DateTime.Today.AddDays(1); UpdateChips(); input.Box.Focus(); };
            chipDate.Click += (s, e) => ShowDatePicker();
            chipTime.Click += (s, e) => ShowTimePicker();
            chipAdd.Click += (s, e) => AddTask();
            dayChips.Controls.AddRange(new Control[] { chipToday, chipTomorrow, chipDate, chipTime });
            chipRow.Controls.Add(dayChips);
            chipRow.Controls.Add(chipAdd);
            dayChips.BringToFront();

            inputArea.Controls.Add(chipRow);
            inputArea.Controls.Add(input);

            // Which day the list shows: one day (today by default), or everything.
            viewRow = new Panel { Dock = DockStyle.Top, Height = Ui.P(40), Padding = new Padding(Ui.P(14), 0, Ui.P(14), Ui.P(8)) };
            viewRow.Paint += (s, e) => { using (Pen p = new Pen(T.Border)) e.Graphics.DrawLine(p, 0, viewRow.Height - 1, viewRow.Width, viewRow.Height - 1); };
            viewChips = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = Padding.Empty, Margin = Padding.Empty };
            chipPrev = new Chip(T, Ui.GlyphLeft);
            chipViewDay = new Chip(T, Ui.GlyphCalendar);
            chipNext = new Chip(T, Ui.GlyphRight);
            chipAll = new Chip(T, Ui.GlyphList);
            chipPrev.Click += (s, e) => SetViewDay((viewDay ?? DateTime.Today).AddDays(-1));
            chipNext.Click += (s, e) => SetViewDay((viewDay ?? DateTime.Today).AddDays(1));
            chipViewDay.Click += (s, e) => { if (viewDay.HasValue) ShowViewDayPicker(); else SetViewDay(DateTime.Today); };
            chipAll.Click += (s, e) => SetViewDay(viewDay.HasValue ? (DateTime?)null : DateTime.Today);
            viewChips.Controls.AddRange(new Control[] { chipPrev, chipViewDay, chipNext, chipAll });
            viewRow.Controls.Add(viewChips);

            list = new TaskList(T) { Dock = DockStyle.Fill };
            list.ToggleRequested += t => BeginInvoke(new Action(() => SetDone(t.id, !t.done)));
            list.RenameRequested += (t, title) => BeginInvoke(new Action(() => Rename(t.id, title)));
            list.DeleteRequested += t => BeginInvoke(new Action(() => Delete(t.id)));
            list.MenuRequested += (t, p) => { menuTask = t; itemMenu.Show(list, p); };

            footer = new Panel { Dock = DockStyle.Bottom, Height = Ui.P(50), Padding = new Padding(Ui.P(14), Ui.P(10), Ui.P(14), Ui.P(10)) };
            footer.Paint += (s, e) => { using (Pen p = new Pen(T.Border)) e.Graphics.DrawLine(p, 0, 0, footer.Width, 0); };
            footerChips = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = Padding.Empty, Margin = Padding.Empty };
            chipDone = new Chip(T, Ui.GlyphCheck) { Selected = config.showDone };
            chipTop = new Chip(T, Ui.GlyphPin) { Selected = config.onTop };
            chipLang = new Chip(T, Ui.GlyphGlobe);
            chipDone.Click += (s, e) => { config.showDone = !config.showDone; chipDone.Selected = config.showDone; chipDone.Invalidate(); Store.SaveConfig(config); Fill(); };
            chipTop.Click += (s, e) => { config.onTop = !config.onTop; chipTop.Selected = config.onTop; chipTop.Invalidate(); TopMost = config.onTop; Store.SaveConfig(config); };
            chipLang.Click += (s, e) => SetLang(L.Lang == "ar" ? "en" : "ar");
            footerChips.Controls.AddRange(new Control[] { chipDone, chipTop, chipLang });
            footer.Controls.Add(footerChips);

            Controls.Add(list);
            Controls.Add(viewRow);
            Controls.Add(inputArea);
            Controls.Add(header);
            Controls.Add(footer);
            list.BringToFront();

            // right-click menu on a task
            itemMenu = new ContextMenuStrip();
            miDone = new ToolStripMenuItem("", null, (s, e) => { if (menuTask != null) SetDone(menuTask.id, !menuTask.done); });
            miToday = new ToolStripMenuItem("", null, (s, e) => { if (menuTask != null) MoveTask(menuTask.id, DateTime.Today); });
            miTomorrow = new ToolStripMenuItem("", null, (s, e) => { if (menuTask != null) MoveTask(menuTask.id, DateTime.Today.AddDays(1)); });
            miEdit = new ToolStripMenuItem("", null, (s, e) => list.BeginEditSelected());
            miDelete = new ToolStripMenuItem("", null, (s, e) => { if (menuTask != null) Delete(menuTask.id); });
            itemMenu.Items.AddRange(new ToolStripItem[] { miDone, miToday, miTomorrow, miEdit, new ToolStripSeparator(), miDelete });
            itemMenu.Opening += (s, e) => { if (menuTask != null) miDone.Text = menuTask.done ? L.T("MarkUndone") : L.T("MarkDone"); };

            // tray
            trayMenu = new ContextMenuStrip();
            miOpen = new ToolStripMenuItem("", null, (s, e) => ShowWindow());
            miLangEn = new ToolStripMenuItem("English", null, (s, e) => SetLang("en"));
            miLangAr = new ToolStripMenuItem("العربية", null, (s, e) => SetLang("ar"));
            miLang = new ToolStripMenuItem("");
            miLang.DropDownItems.AddRange(new ToolStripItem[] { miLangEn, miLangAr });
            miThemeSystem = new ToolStripMenuItem("", null, (s, e) => SetTheme("system"));
            miThemeLight = new ToolStripMenuItem("", null, (s, e) => SetTheme("light"));
            miThemeDark = new ToolStripMenuItem("", null, (s, e) => SetTheme("dark"));
            miTheme = new ToolStripMenuItem("");
            miTheme.DropDownItems.AddRange(new ToolStripItem[] { miThemeSystem, miThemeLight, miThemeDark });
            miExit = new ToolStripMenuItem("", null, (s, e) => { reallyExit = true; Close(); });
            trayMenu.Items.AddRange(new ToolStripItem[] { miOpen, miLang, miTheme, new ToolStripSeparator(), miExit });

            tray = new NotifyIcon { Icon = Icon, Visible = true, ContextMenuStrip = trayMenu, Text = "Taskbit" };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleWindow(); };
            tray.BalloonTipClicked += (s, e) => ShowWindow();
        }

        // ---------- language and theme ----------

        void ApplyLanguage()
        {
            bool rtl = L.Rtl;
            RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
            chipAdd.Dock = rtl ? DockStyle.Left : DockStyle.Right;
            Padding m = rtl ? new Padding(Ui.P(6), 0, 0, 0) : new Padding(0, 0, Ui.P(6), 0);
            foreach (Control c in dayChips.Controls) c.Margin = m;
            foreach (Control c in viewChips.Controls) c.Margin = m;
            foreach (Control c in footerChips.Controls) c.Margin = m;
            // Earlier days sit on the reading-start side, so the arrows swap in Arabic.
            chipPrev.Glyph = rtl ? Ui.GlyphRight : Ui.GlyphLeft;
            chipNext.Glyph = rtl ? Ui.GlyphLeft : Ui.GlyphRight;

            chipToday.Text = L.T("Today");
            chipTomorrow.Text = L.T("Tomorrow");
            chipAdd.Text = L.T("Add");
            chipDone.Text = L.T("ShowDone");
            chipTop.Text = L.T("OnTop");
            chipLang.Text = L.T("LangSwitch");
            tips.SetToolTip(chipDate, L.T("PickDate"));
            tips.SetToolTip(chipTime, L.T("TimeTip"));
            chipAll.Text = L.T("ViewAll");
            tips.SetToolTip(chipPrev, L.T("PrevDay"));
            tips.SetToolTip(chipNext, L.T("NextDay"));
            tips.SetToolTip(chipViewDay, L.T("ViewDayTip"));

            miToday.Text = L.T("MoveToday");
            miTomorrow.Text = L.T("MoveTomorrow");
            miEdit.Text = L.T("Edit");
            miDelete.Text = L.T("Delete");
            miOpen.Text = L.T("Open");
            miLang.Text = L.T("Language");
            miTheme.Text = L.T("Theme");
            miThemeSystem.Text = L.T("ThemeSystem");
            miThemeLight.Text = L.T("ThemeLight");
            miThemeDark.Text = L.T("ThemeDark");
            miExit.Text = L.T("Exit");
            miLangAr.Checked = L.Lang == "ar";
            miLangEn.Checked = L.Lang == "en";
            itemMenu.RightToLeft = RightToLeft;
            trayMenu.RightToLeft = RightToLeft;

            SetCue();
            UpdateChips();
            Fill();
        }

        void ApplyTheme()
        {
            BackColor = T.Bg;
            foreach (Control c in new Control[] { header, inputArea, chipRow, dayChips, viewRow, viewChips, footer, footerChips, list })
                c.BackColor = T.Bg;
            input.Restyle();
            foreach (ToolStripMenuItem mi in new[] { miThemeSystem, miThemeLight, miThemeDark })
                mi.Checked = (mi == miThemeSystem && config.theme == "system") || (mi == miThemeLight && config.theme == "light") || (mi == miThemeDark && config.theme == "dark");
            foreach (ContextMenuStrip menu in new[] { itemMenu, trayMenu })
            {
                menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors(T)) { RoundedEdges = false };
                menu.BackColor = T.Bg;
                menu.Font = Ui.Base;
                foreach (ToolStripItem it in AllItems(menu.Items)) { it.ForeColor = T.Text; it.Padding = new Padding(Ui.P(2), Ui.P(3), Ui.P(2), Ui.P(3)); }
            }
            ApplyTitleBar();
            Invalidate(true);
        }

        static IEnumerable<ToolStripItem> AllItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem it in items)
            {
                yield return it;
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null)
                {
                    mi.DropDown.BackColor = it.Owner != null ? it.Owner.BackColor : SystemColors.Menu;
                    foreach (ToolStripItem sub in AllItems(mi.DropDownItems)) yield return sub;
                }
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        void ApplyTitleBar()
        {
            if (!IsHandleCreated) return;
            int v = T.IsDark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(Handle, 20, ref v, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref v, 4);
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyTitleBar();
        }

        void OnSystemPrefs(object sender, UserPreferenceChangedEventArgs e)
        {
            if (config.theme != "system") return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    bool dark = Theme.WindowsIsDark();
                    if (dark != T.IsDark) { T.Set(dark); ApplyTheme(); }
                }));
            }
            catch { }
        }

        void SetLang(string lang)
        {
            config.lang = lang;
            L.Lang = lang;
            Store.SaveConfig(config);
            ApplyLanguage();
            ApplyTheme();
        }

        void SetTheme(string theme)
        {
            config.theme = theme;
            Store.SaveConfig(config);
            T.Set(WantDark());
            ApplyTheme();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        void SetCue()
        {
            if (input.Box.IsHandleCreated)
                SendMessage(input.Box.Handle, 0x1501 /* EM_SETCUEBANNER */, (IntPtr)1, L.T("AddPlaceholder"));
        }

        // ---------- date and time chips ----------

        CultureInfo DisplayCulture
        {
            get
            {
                CultureInfo ci = (CultureInfo)(L.Rtl ? new CultureInfo("ar-SY") : new CultureInfo("en-GB")).Clone();
                ci.DateTimeFormat.Calendar = new GregorianCalendar();
                return ci;
            }
        }

        string ShortDay(DateTime d) { return d.ToString("ddd d MMM", DisplayCulture); }

        void UpdateChips()
        {
            DateTime today = DateTime.Today;
            if (selDay < today) selDay = today;
            chipToday.Selected = selDay == today;
            chipTomorrow.Selected = selDay == today.AddDays(1);
            bool custom = !chipToday.Selected && !chipTomorrow.Selected;
            chipDate.Selected = custom;
            chipDate.Text = custom ? ShortDay(selDay) : "";
            chipTime.Selected = selTime != null;
            chipTime.Text = selTime ?? "";

            chipViewDay.Text = viewDay.HasValue ? DayLabel(viewDay.Value) : L.T("Today");
            chipViewDay.Selected = viewDay.HasValue;
            chipAll.Selected = !viewDay.HasValue;
            chipPrev.Visible = chipNext.Visible = viewDay.HasValue;
            foreach (Chip c in new[] { chipToday, chipTomorrow, chipDate, chipTime, chipAdd, chipDone, chipTop, chipLang, chipPrev, chipViewDay, chipNext, chipAll }) { c.Fit(); c.Invalidate(); }
        }

        /// <summary>Today, Tomorrow, Yesterday, or a short date.</summary>
        string DayLabel(DateTime d)
        {
            DateTime today = DateTime.Today;
            if (d == today) return L.T("Today");
            if (d == today.AddDays(1)) return L.T("Tomorrow");
            if (d == today.AddDays(-1)) return L.T("Yesterday");
            return ShortDay(d);
        }

        /// <summary>Shows one day in the list, or every open task when day is null.
        /// New tasks then go to the shown day too, unless it is in the past.</summary>
        void SetViewDay(DateTime? day)
        {
            viewDay = day.HasValue ? day.Value.Date : (DateTime?)null;
            if (viewDay.HasValue && viewDay.Value >= DateTime.Today) selDay = viewDay.Value;
            else if (!viewDay.HasValue) selDay = DateTime.Today;
            UpdateChips();
            Fill();
        }

        void ShowViewDayPicker()
        {
            // Past days can be looked at too, so the calendar goes back a year.
            CalendarView cal = new CalendarView(T, viewDay ?? DateTime.Today, DateTime.Today.AddYears(-1)) { RightToLeft = RightToLeft };
            cal.Picked += d => { ClosePopup(); SetViewDay(d); };
            ShowPopup(cal, chipViewDay);
        }

        PopupForm openPopup;

        void ShowPopup(Control content, Control anchor)
        {
            if (openPopup != null && !openPopup.IsDisposed) openPopup.Close();
            popupPicked = false;
            openPopup = new PopupForm(T, content);
            openPopup.FormClosed += (s, e) =>
            {
                // Picked something: come back to the window. Clicked elsewhere: let it tuck away.
                if (popupPicked) { if (Visible) Activate(); }
                else BeginInvoke(new Action(MaybeTuckAway));
            };
            openPopup.ShowUnder(this, anchor, L.Rtl);
            if (!openPopup.IsDisposed) content.Focus();
        }

        bool popupPicked;

        void ClosePopup()
        {
            popupPicked = true;
            if (openPopup != null && !openPopup.IsDisposed) openPopup.Close();
            openPopup = null;
        }

        DateTime lastTucked = DateTime.MinValue;

        /// <summary>Hide the window when the user has moved on to something else (unless pinned on top).</summary>
        void MaybeTuckAway()
        {
#if SELFTEST
            return;
#else
            if (!Visible || config.onTop) return;
            if (Form.ActiveForm == this) return;
            if (openPopup != null && !openPopup.IsDisposed && openPopup.Visible) return;
            Hide();
            lastTucked = DateTime.Now;
#endif
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (IsHandleCreated) BeginInvoke(new Action(MaybeTuckAway));
        }

        void ShowDatePicker()
        {
            CalendarView cal = new CalendarView(T, selDay, DateTime.Today) { RightToLeft = RightToLeft };
            cal.Picked += d => { selDay = d; ClosePopup(); UpdateChips(); input.Box.Focus(); };
            ShowPopup(cal, chipDate);
        }

        void ShowTimePicker()
        {
            // Default: the next full hour today, 09:00 on another day.
            int defHour = selDay > DateTime.Today ? 9 : Math.Min(23, DateTime.Now.Hour + 1);
            TimeView tv = new TimeView(T, selTime, defHour) { RightToLeft = RightToLeft };
            tv.Picked += v => { selTime = v; ClosePopup(); UpdateChips(); input.Box.Focus(); };
            ShowPopup(tv, chipTime);
        }

        // ---------- data ----------

        void ReloadIfChanged(bool force)
        {
            DateTime w = File.Exists(Store.TasksPath) ? File.GetLastWriteTimeUtc(Store.TasksPath) : DateTime.MinValue;
            if (!force && w == lastWrite) return;
            lastWrite = w;
            data = Store.Load();
            Fill();
        }

        void Change(Action<TaskData> change)
        {
            Store.Update(change);
            ReloadIfChanged(true);
        }

        void Fill()
        {
            if (list == null) return;
            DateTime today = DateTime.Today, tomorrow = today.AddDays(1);
            CultureInfo ci = DisplayCulture;
            List<TaskItem> open = data.tasks.Where(t => !t.done).OrderBy(t => t.SortKey(), StringComparer.Ordinal).ToList();
            List<Row> rows = new List<Row>();

            if (viewDay.HasValue)
            {
                // One day only: that day's open tasks, and its finished ones when "Completed" is on.
                DateTime v = viewDay.Value;
                AddGroup(rows, DayLabel(v), open.Where(t => t.GetDay() == v), t => t.time ?? "", false);
                if (config.showDone)
                    AddGroup(rows, L.T("Done"), data.tasks.Where(t => t.done && t.GetDay() == v).OrderByDescending(t => t.doneAt ?? "", StringComparer.Ordinal), t => t.time ?? "", false);
            }
            else
            {
                AddGroup(rows, L.T("Overdue"), open.Where(t => t.GetDay() < today), t => ShortDay(t.GetDay()), true);
                AddGroup(rows, L.T("Today"), open.Where(t => t.GetDay() == today), t => t.time ?? "", false);
                AddGroup(rows, L.T("Tomorrow"), open.Where(t => t.GetDay() == tomorrow), t => t.time ?? "", false);
                AddGroup(rows, L.T("Upcoming"), open.Where(t => t.GetDay() > tomorrow), t => ShortDay(t.GetDay()) + (t.HasTime() ? "  " + t.time : ""), false);
                if (config.showDone)
                    AddGroup(rows, L.T("Done"), data.tasks.Where(t => t.done).OrderByDescending(t => t.doneAt ?? "", StringComparer.Ordinal).Take(50), t => ShortDay(t.GetDay()), false);
            }
            list.SetRows(rows);

            int left = open.Count(t => t.GetDay() <= today);
            header.Title = today.ToString("dddd", ci);
            header.Sub = today.ToString("d MMMM yyyy", ci);
            header.Badge = left > 0 ? string.Format(L.T("LeftToday"), left) : L.T("AllClear");
            header.BadgeDone = left == 0;
            header.Invalidate();
            tray.Text = "Taskbit" + (left > 0 ? " (" + left + ")" : "");
        }

        void AddGroup(List<Row> rows, string title, IEnumerable<TaskItem> tasks, Func<TaskItem, string> meta, bool overdue)
        {
            List<TaskItem> items = tasks.ToList();
            if (items.Count == 0) return;
            string head = (L.Rtl ? title : title.ToUpperInvariant()) + "   " + items.Count;
            rows.Add(new Row { IsHeader = true, Text = head, Overdue = overdue });
            foreach (TaskItem t in items) rows.Add(new Row { Task = t, Meta = meta(t), Overdue = overdue && !t.done });
        }

        // ---------- actions ----------

        void AddTask()
        {
            string title = input.Box.Text.Trim();
            if (title.Length == 0) { input.Box.Focus(); return; }
            DateTime day = selDay;
            string time = selTime;
            Change(d => d.tasks.Add(Store.NewTask(title, day, time)));
            input.Box.Clear();
            selTime = null;
            UpdateChips();
            input.Box.Focus();
        }

        static TaskItem ById(TaskData d, string id) { return d.tasks.FirstOrDefault(x => x.id == id); }

        void SetDone(string id, bool done) { Change(d => { TaskItem t = ById(d, id); if (t != null) Store.SetDone(t, done); }); }
        void Rename(string id, string title) { Change(d => { TaskItem t = ById(d, id); if (t != null) t.title = title; }); }
        void Delete(string id) { Change(d => d.tasks.RemoveAll(x => x.id == id)); }

        void MoveTask(string id, DateTime day)
        {
            Change(d =>
            {
                TaskItem t = ById(d, id);
                if (t == null) return;
                t.date = Dates.Iso(day);
                t.notified = false;
            });
        }

        // ---------- timer: live reload, day change, reminders ----------

        void OnTick()
        {
            if (DateTime.Today != lastDay)
            {
                // After midnight, a list that was showing "today" moves on to the new today.
                if (viewDay == lastDay) viewDay = DateTime.Today;
                lastDay = DateTime.Today;
                UpdateChips();
                ReloadIfChanged(true);
            }
            else ReloadIfChanged(false);
            CheckReminders();
        }

        void CheckReminders()
        {
            DateTime now = DateTime.Now;
            List<TaskItem> due = data.tasks.Where(t => !t.done && !t.notified && t.GetDueAt().HasValue && t.GetDueAt().Value <= now).ToList();
            if (due.Count == 0) return;

            // Reminders missed by more than an hour (the computer was off or asleep) are marked quietly,
            // unless the task asked to catch up: then it still shows for the rest of the day or its hours.
            List<TaskItem> show = due.Where(t => now < t.ShowUntil().Value).ToList();
            HashSet<string> ids = new HashSet<string>(due.Select(t => t.id));
            Change(d => { foreach (TaskItem t in d.tasks) if (ids.Contains(t.id)) t.notified = true; });

            if (show.Count > 0)
            {
                string body = string.Join("\n", show.Select(t =>
                    t.time + "  " + t.title + (now - t.GetDueAt().Value >= TimeSpan.FromMinutes(5) ? "  (" + L.T("Missed") + ")" : "")));
                tray.ShowBalloonTip(15000, L.T("Reminder"), body, ToolTipIcon.Info);
                System.Media.SystemSounds.Asterisk.Play();
            }
        }

        // ---------- window and tray ----------

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        void ShowWindow()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            input.Box.Focus();
        }

        void ToggleWindow()
        {
            // Clicking the tray icon first takes focus away, which already tucked the window away:
            // that click meant "close", so don't pop it straight back up.
            if ((DateTime.Now - lastTucked).TotalMilliseconds < 400) return;
            if (Visible && WindowState != FormWindowState.Minimized) Hide();
            else ShowWindow();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            input.Box.Focus();
#if SELFTEST
            SelfTest();
#endif
        }

#if SELFTEST
        // Built only by tests/selftest.ps1: drives the UI in-process and saves pictures of each step.
        void SelfTest()
        {
            string dir = Store.Dir;
            Action<Control, string> snap = (c, name) =>
            {
                using (Bitmap b = new Bitmap(c.Width, c.Height)) { c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size)); b.Save(Path.Combine(dir, name + ".png")); }
            };
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 700 };
            int step = 0;
            t.Tick += (s, e) =>
            {
                try
                {
                    switch (step++)
                    {
                        case 0: InvokeOnClick(chipTime, EventArgs.Empty); break;
                        case 1:
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "taskbar button=" + ShowInTaskbar + "\n");
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "time popup visible=" + (openPopup != null && openPopup.Visible) + " bounds=" + (openPopup != null ? openPopup.Bounds.ToString() : "") + "\n");
                            if (openPopup != null) snap(openPopup, "popup-time");
                            TimeView tv = (TimeView)openPopup.Controls[0];
                            tv.Hour = 18; tv.Minute = 30;
                            tv.Commit();
                            break;
                        case 2: InvokeOnClick(chipDate, EventArgs.Empty); break;
                        case 3:
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "date popup visible=" + (openPopup != null && openPopup.Visible) + " bounds=" + (openPopup != null ? openPopup.Bounds.ToString() : "") + "\n");
                            if (openPopup != null) snap(openPopup, "popup-date");
                            selDay = DateTime.Today.AddDays(3); ClosePopup(); UpdateChips();
                            break;
                        case 4:
                            input.Box.Text = "Self-test task";
                            InvokeOnClick(chipAdd, EventArgs.Empty);
                            break;
                        case 5:
                            // The list opens on today, so a task three days ahead is not in it yet.
                            snap(this, "main-after-add");
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "view=" + (viewDay.HasValue ? Dates.Iso(viewDay.Value) : "all") + " tasks=" + data.tasks.Count + " first=" + (data.tasks.Count > 0 ? data.tasks[0].title + " " + data.tasks[0].date + " " + data.tasks[0].time : "") + "\n");
                            InvokeOnClick(chipNext, EventArgs.Empty);
                            InvokeOnClick(chipNext, EventArgs.Empty);
                            InvokeOnClick(chipNext, EventArgs.Empty);
                            break;
                        case 6:
                            snap(this, "view-day");
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "view=" + (viewDay.HasValue ? Dates.Iso(viewDay.Value) : "all") + " selDay=" + Dates.Iso(selDay) + "\n");
                            list.Focus();
                            list.SelectedId = data.tasks[0].id;
                            SetDone(data.tasks[0].id, true);
                            break;
                        case 7:
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "done=" + data.tasks[0].done + "\n");
                            snap(this, "main-after-done");
                            InvokeOnClick(chipAll, EventArgs.Empty);
                            break;
                        case 8:
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "view=" + (viewDay.HasValue ? Dates.Iso(viewDay.Value) : "all") + "\n");
                            snap(this, "view-all");
                            InvokeOnClick(chipViewDay, EventArgs.Empty);
                            break;
                        case 9:
                            File.AppendAllText(Path.Combine(dir, "selftest.log"), "view=" + (viewDay.HasValue ? Dates.Iso(viewDay.Value) : "all") + "\n");
                            snap(this, "view-today");
                            t.Stop(); reallyExit = true; Close();
                            break;
                    }
                }
                catch (Exception ex) { Program.LogError(ex); t.Stop(); reallyExit = true; Close(); }
            };
            t.Start();
        }
#endif

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                // Closing the window keeps Taskbit in the tray so reminders still arrive.
                e.Cancel = true;
                Hide();
                if (!toldAboutTray)
                {
                    toldAboutTray = true;
                    tray.ShowBalloonTip(4000, "Taskbit", L.T("StillRunning"), ToolTipIcon.None);
                }
                return;
            }
            SystemEvents.UserPreferenceChanged -= OnSystemPrefs;
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosing(e);
        }
    }
}
