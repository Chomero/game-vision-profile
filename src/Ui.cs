// User interface for Competitive Display by Chomero: theme, custom-drawn controls,
// the main window and the profile editor. C# 5 (see build.ps1).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameDisplaySwitcher
{
    // =====================================================================
    //  Theme. Night navy and spider-lily blue, taken from the Chomero artwork
    //  in the header. Blue only marks what is on: the active profile, ticked
    //  options, the main button.
    // =====================================================================
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(10, 13, 32);
        public static readonly Color Surface = Color.FromArgb(19, 25, 58);
        public static readonly Color SurfaceHover = Color.FromArgb(25, 33, 74);
        public static readonly Color SurfacePress = Color.FromArgb(32, 42, 92);
        public static readonly Color Line = Color.FromArgb(29, 37, 80);
        public static readonly Color LineStrong = Color.FromArgb(50, 62, 120);
        public static readonly Color Text = Color.FromArgb(234, 237, 250);
        public static readonly Color Text2 = Color.FromArgb(150, 160, 205);
        public static readonly Color Text3 = Color.FromArgb(98, 108, 158);
        public static readonly Color Accent = Color.FromArgb(58, 88, 255);
        public static readonly Color AccentHover = Color.FromArgb(84, 111, 255);
        public static readonly Color AccentPress = Color.FromArgb(44, 70, 220);
        public static readonly Color AccentText = Color.FromArgb(132, 156, 255);
        public static readonly Color Error = Color.FromArgb(255, 120, 130);

        static readonly Dictionary<string, Image> art = new Dictionary<string, Image>();

        /// <summary>Chomero artwork built into the exe from assets\ (null if the build had none).</summary>
        public static Image Art(string name)
        {
            Image img;
            if (art.TryGetValue(name, out img)) return img;
            img = null;
            try
            {
                using (var s = typeof(Theme).Assembly.GetManifestResourceStream("GameDisplaySwitcher." + name))
                    if (s != null) using (var src = Image.FromStream(s)) img = new Bitmap(src);
            }
            catch { img = null; }
            art[name] = img;
            return img;
        }

        public static Image Banner { get { return Art("banner.jpg"); } }

        static readonly string thaiFont = Pick("Leelawadee UI", "Leelawadee", "Tahoma");
        static readonly string numFont = Pick("Bahnschrift", "Segoe UI");
        static readonly string numFontStrong = Pick("Bahnschrift SemiBold", "Segoe UI Semibold", "Segoe UI");
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        static string Pick(params string[] names)
        {
            foreach (var n in names)
                using (var f = new Font(n, 10f))
                    if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return n;
            return names[names.Length - 1];
        }

        static Font Get(string family, float size, FontStyle style)
        {
            string key = family + "|" + size + "|" + (int)style;
            Font f;
            if (!cache.TryGetValue(key, out f)) { f = new Font(family, size, style); cache[key] = f; }
            return f;
        }

        /// <summary>Thai-capable text font.</summary>
        public static Font UI(float size, bool bold = false)
        {
            return Get(thaiFont, size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        /// <summary>Technical font for numbers and Latin names (Bahnschrift).</summary>
        public static Font Num(float size, bool strong = false)
        {
            return Get(strong ? numFontStrong : numFont, size, FontStyle.Regular);
        }

        public static Font For(string text, float size, bool strong)
        {
            return HasThai(text) ? UI(size * 0.9f, strong) : Num(size, strong);
        }

        static bool HasThai(string s)
        {
            foreach (char c in s ?? "") if (c >= '฀' && c <= '๿') return true;
            return false;
        }

        // ---------- text runs (mixed Bahnschrift / Thai on one line) ----------
        public struct Run
        {
            public string Text;
            public Font Font;
            public Color Color;
            public Run(string text, Font font, Color color) { Text = text; Font = font; Color = color; }
        }

        const TextFormatFlags RunFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                         TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        public static void DrawRuns(Graphics g, IList<Run> runs, int x, int y, int h, int gap)
        {
            foreach (var r in runs)
            {
                int w = TextRenderer.MeasureText(g, r.Text, r.Font, Size.Empty, RunFlags).Width;
                TextRenderer.DrawText(g, r.Text, r.Font, new Rectangle(x, y, w + 2, h), r.Color, RunFlags);
                x += w + gap;
            }
        }

        public static int RunsWidth(Graphics g, IList<Run> runs, int gap)
        {
            int total = 0;
            foreach (var r in runs) total += TextRenderer.MeasureText(g, r.Text, r.Font, Size.Empty, RunFlags).Width + gap;
            return runs.Count > 0 ? total - gap : 0;
        }

        public static Run[] Specs(int w, int h, int hz, string colour, float size, Color color)
        {
            var dot = new Run("·", Num(size), Text3);
            return new[]
            {
                new Run(w + " × " + h, Num(size), color), dot,
                new Run(hz + " Hz", Num(size), color), dot,
                new Run("สี " + colour, UI(size * 0.92f), color)
            };
        }

        // ---------- profile icon tiles ----------
        public static readonly Color Tile = Color.FromArgb(24, 31, 70);

        /// <summary>
        /// Rounded tile with the game's own icon (taken from the game's files on this PC),
        /// a monitor glyph for the normal desktop profile, or the first letter as a fallback.
        /// </summary>
        public static void DrawTile(Graphics g, Rectangle r, Preset p)
        {
            var oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Bitmap icon = (p == null || p.IsNormal) ? null : GameIcons.Scaled(p, r.Width);
            using (var path = Round(r, Math.Max(3, r.Width / 5)))
            {
                using (var b = new SolidBrush(Tile)) g.FillPath(b, path);
                if (icon != null)
                {
                    using (var tb = new TextureBrush(icon, WrapMode.Clamp))
                    {
                        tb.TranslateTransform(r.X, r.Y);
                        g.FillPath(tb, path);
                    }
                }
                else if (p == null || p.IsNormal)
                {
                    DrawMonitor(g, r);
                }
                else
                {
                    string letter = (p.Name ?? "").Trim();
                    letter = letter.Length > 0 ? letter.Substring(0, 1).ToUpperInvariant() : "?";
                    TextRenderer.DrawText(g, letter, For(letter, r.Height * 0.36f, true), r, Text2,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
            g.SmoothingMode = oldSmooth;
        }

        static void DrawMonitor(Graphics g, Rectangle r)
        {
            float w = r.Width * 0.5f, h = w * 0.62f;
            float x = r.X + (r.Width - w) / 2f, y = r.Y + (r.Height - h) / 2f - r.Height * 0.06f;
            float stroke = Math.Max(1.2f, r.Width / 28f);
            using (var pen = new Pen(Text2, stroke) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                using (var screen = Round(new Rectangle((int)x, (int)y, (int)w, (int)h), Math.Max(1, (int)(r.Width / 22f))))
                    g.DrawPath(pen, screen);
                float cx = r.X + r.Width / 2f, by = y + h;
                g.DrawLine(pen, cx, by, cx, by + h * 0.28f);
                g.DrawLine(pen, cx - w * 0.22f, by + h * 0.3f, cx + w * 0.22f, by + h * 0.3f);
            }
        }

        /// <summary>The tile rendered into a bitmap (for menu images).</summary>
        public static Bitmap TileBitmap(Preset p, int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawTile(g, new Rectangle(0, 0, size, size), p);
            }
            return bmp;
        }

        // ---------- shapes / window helpers ----------
        public static GraphicsPath Round(Rectangle r, int radius, bool top = true, bool bottom = true)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (top) { p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); }
            else p.AddLine(r.X, r.Y, r.Right, r.Y);
            if (bottom) { p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); }
            else p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        public static void FocusRing(Graphics g, Rectangle r)
        {
            using (var pen = new Pen(Text3) { DashStyle = DashStyle.Dot })
                g.DrawRectangle(pen, r.X + 2, r.Y + 2, r.Width - 5, r.Height - 5);
        }

        public static Icon AppIcon(int size)
        {
            try
            {
                using (var s = typeof(Theme).Assembly.GetManifestResourceStream("GameDisplaySwitcher.app.ico"))
                    if (s != null) return new Icon(s, size, size);
            }
            catch { }
            return SystemIcons.Application;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        public static void DarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
                // Windows 11: navy caption to match the window (Windows 10 ignores this and stays dark grey).
                int caption = Bg.R | (Bg.G << 8) | (Bg.B << 16);
                DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
            }
            catch { }
        }

        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        public static Label Caption(string text, int x, int y)
        {
            return new Label
            {
                Text = text, ForeColor = Text2, Font = UI(9f), AutoSize = true,
                Location = new Point(x - 2, y), BackColor = Color.Transparent
            };
        }

        public static Label Section(string text, int x, int y)
        {
            return new Label
            {
                Text = text, ForeColor = Text3, Font = UI(8.5f), AutoSize = true,
                Location = new Point(x - 2, y), BackColor = Color.Transparent
            };
        }
    }

    /// <summary>
    /// Finds and caches each game's icon. Sources, in order: the icon picked in the editor,
    /// the icon Windows lists for the installed game (Programs and Features), the launcher's icon.
    /// Only files on disk are read; the running game is never touched.
    /// </summary>
    static class GameIcons
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        static readonly Dictionary<string, Bitmap> source = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, Bitmap> scaled = new Dictionary<string, Bitmap>();
        static List<KeyValuePair<string, string>> installed;   // DisplayName -> DisplayIcon

        static string Key(Preset p)
        {
            return (p.IconPath ?? "") + "|" + (p.Name ?? "") + "|" + (p.LaunchPath ?? "");
        }

        public static Bitmap Scaled(Preset p, int size)
        {
            string key = Key(p) + "|" + size;
            Bitmap bmp;
            if (scaled.TryGetValue(key, out bmp)) return bmp;
            var src = Source(p);
            if (src != null)
            {
                bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, size, size));
                }
            }
            scaled[key] = bmp;
            return bmp;
        }

        static Bitmap Source(Preset p)
        {
            string key = Key(p);
            Bitmap bmp;
            if (source.TryGetValue(key, out bmp)) return bmp;
            bmp = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(p.IconPath)) bmp = LoadSpec(p.IconPath);
                if (bmp == null) bmp = FromInstalledGames(p.Name);
                if (bmp == null && p.CanLaunch) bmp = LoadSpec(p.LaunchPath);
            }
            catch { bmp = null; }
            source[key] = bmp;
            return bmp;
        }

        static string Normalize(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        static Bitmap FromInstalledGames(string name)
        {
            string want = Normalize(name);
            if (want.Length < 3) return null;
            if (installed == null) installed = ReadInstalled();
            // Exact name first, then "PUBG" -> "PUBG: BATTLEGROUNDS" style matches.
            foreach (var pass in new[] { 0, 1 })
            {
                foreach (var kv in installed)
                {
                    string have = Normalize(kv.Key);
                    bool match = pass == 0 ? have == want
                                           : have.Length >= 3 && (have.StartsWith(want) || want.StartsWith(have));
                    if (!match) continue;
                    var bmp = LoadSpec(kv.Value);
                    if (bmp != null) return bmp;
                }
            }
            return null;
        }

        static List<KeyValuePair<string, string>> ReadInstalled()
        {
            var list = new List<KeyValuePair<string, string>>();
            var roots = new[]
            {
                new KeyValuePair<Microsoft.Win32.RegistryKey, string>(Microsoft.Win32.Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
                new KeyValuePair<Microsoft.Win32.RegistryKey, string>(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                new KeyValuePair<Microsoft.Win32.RegistryKey, string>(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall")
            };
            foreach (var root in roots)
            {
                try
                {
                    using (var key = root.Key.OpenSubKey(root.Value))
                    {
                        if (key == null) continue;
                        foreach (var sub in key.GetSubKeyNames())
                        {
                            using (var k = key.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                var dn = k.GetValue("DisplayName") as string;
                                var di = k.GetValue("DisplayIcon") as string;
                                if (!string.IsNullOrWhiteSpace(dn) && !string.IsNullOrWhiteSpace(di))
                                    list.Add(new KeyValuePair<string, string>(dn, di));
                            }
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        /// <summary>Load "path", "path,index" or "\"path\",index" (.ico / .exe / .dll / .png / .jpg).</summary>
        static Bitmap LoadSpec(string spec)
        {
            string s = (spec ?? "").Trim();
            if (s.Length == 0 || s.Contains("://")) return null;
            int index = 0;
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                string rest = end > 0 ? s.Substring(end + 1).Trim() : "";
                s = end > 0 ? s.Substring(1, end - 1) : s.Trim('"');
                if (rest.StartsWith(",")) int.TryParse(rest.Substring(1).Trim(), out index);
            }
            else
            {
                int comma = s.LastIndexOf(',');
                int n;
                if (comma > 0 && int.TryParse(s.Substring(comma + 1).Trim(), out n)) { index = n; s = s.Substring(0, comma).Trim(); }
            }
            if (!File.Exists(s)) return null;

            string ext = Path.GetExtension(s).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
            {
                using (var fs = File.OpenRead(s))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            if (ext == ".ico")
            {
                using (var ico = new Icon(s, 128, 128)) return ico.ToBitmap();
            }
            var handles = new IntPtr[1];
            var ids = new int[1];
            if (PrivateExtractIcons(s, index, 128, 128, handles, ids, 1, 0) > 0 && handles[0] != IntPtr.Zero)
            {
                try
                {
                    using (var ico = Icon.FromHandle(handles[0])) return ico.ToBitmap();
                }
                finally { DestroyIcon(handles[0]); }
            }
            return null;
        }
    }

    /// <summary>Dark menus for the tray icon and drop-downs.</summary>
    class DarkRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p = new Pen(Theme.LineStrong))
                e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            using (var b = new SolidBrush(Theme.SurfaceHover))
                e.Graphics.FillRectangle(b, 3, 1, e.Item.Width - 6, e.Item.Height - 2);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var mi = e.Item as ToolStripMenuItem;
            bool isShortcut = mi != null && e.Text == mi.ShortcutKeyDisplayString;
            e.TextColor = !e.Item.Enabled ? Theme.Text3 : (isShortcut ? Theme.Text3 : Theme.Text);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Text))
                e.Graphics.FillEllipse(b, r.X + r.Width / 2 - 3, r.Y + r.Height / 2 - 3, 7, 7);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }
    }

    // =====================================================================
    //  Custom controls
    // =====================================================================

    /// <summary>Base for clickable custom-drawn controls (hover, press, focus, keyboard).</summary>
    class HotControl : Control
    {
        protected bool Hover, Pressed;

        public HotControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected bool ShowFocus { get { return Focused && ShowFocusCues; } }

        protected void ClearBg(Graphics g)
        {
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
        }
    }

    /// <summary>One profile in the main list: screen preview, name, specs, radio mark.</summary>
    class ProfileRow : HotControl
    {
        public Preset Preset;
        public string Title = "";
        public string Hint = "";
        public bool Active, First = true, Last = true;

        public const int RowHeight = 54;

        public ProfileRow() { Height = RowHeight; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // A plain list: rows only get a fill while hovered, pressed or active.
            bool filled = Pressed || Hover || Active;
            if (filled)
            {
                Color fill = Pressed ? Theme.SurfacePress : (Hover ? Theme.SurfaceHover : Theme.Surface);
                using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6))
                using (var b = new SolidBrush(fill))
                    g.FillPath(b, path);
            }
            else if (!Last)
            {
                using (var p = new Pen(Theme.Line)) g.DrawLine(p, 58, Height - 1, Width - 12, Height - 1);
            }

            var pr = Preset;
            Theme.DrawTile(g, new Rectangle(12, (Height - 34) / 2, 34, 34), pr);

            // Right: settings, then the radio mark.
            int cx = Width - 22, cy = Height / 2;
            var specs = Theme.Specs(pr.Width, pr.Height, pr.Hz, ColorControl.Format(pr), 9.5f, Active ? Theme.Text : Theme.Text2);
            int sw = Theme.RunsWidth(g, specs, 5);
            int sx = cx - 22 - sw;
            Theme.DrawRuns(g, specs, sx, 0, Height, 5);

            // Left: name, with the launch hint under it.
            const TextFormatFlags T = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                                      TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            int tw = Math.Max(40, sx - 16 - 58);
            if (Hint.Length > 0)
            {
                TextRenderer.DrawText(g, Title, Theme.For(Title, 11.5f, true), new Rectangle(58, 8, tw, 22), Theme.Text, T);
                TextRenderer.DrawText(g, Hint, Theme.UI(8.5f), new Rectangle(58, 30, tw, 16), Theme.Text3, T);
            }
            else
            {
                TextRenderer.DrawText(g, Title, Theme.For(Title, 11.5f, true), new Rectangle(58, 0, tw, Height), Theme.Text, T);
            }

            if (Active)
            {
                using (var pen = new Pen(Theme.Accent, 1.8f)) g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
                using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx - 4, cy - 4, 8, 8);
            }
            else
            {
                using (var pen = new Pen(Hover ? Theme.Text3 : Theme.LineStrong, 1.4f)) g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
            }

            if (ShowFocus) Theme.FocusRing(g, ClientRectangle);
        }
    }

    /// <summary>Square check box + label, drawn to match the theme.</summary>
    class CheckRow : HotControl
    {
        bool isChecked;
        public event EventHandler CheckedChanged;

        public CheckRow() { Height = 28; }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(1, (Height - 16) / 2, 15, 15);
            using (var path = Theme.Round(box, 3))
            {
                if (isChecked)
                {
                    using (var b = new SolidBrush(Hover ? Theme.AccentHover : Theme.Accent)) g.FillPath(b, path);
                    using (var pen = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new Point(box.X + 4, box.Y + 8), new Point(box.X + 7, box.Y + 11), new Point(box.X + 11, box.Y + 4) });
                }
                else
                {
                    using (var pen = new Pen(Hover ? Theme.Text3 : Theme.LineStrong, 1.4f)) g.DrawPath(pen, path);
                }
            }
            TextRenderer.DrawText(g, Text, Theme.UI(9.5f), new Rectangle(28, 0, Width - 28, Height),
                Hover ? Theme.Text : Theme.Text2,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (ShowFocus) Theme.FocusRing(g, ClientRectangle);
        }
    }

    enum ButtonKind { Normal, Primary, Quiet, Danger }

    class FlatButton : HotControl, IButtonControl
    {
        public ButtonKind Kind;
        public DialogResult DialogResult { get; set; }

        public FlatButton(string text, ButtonKind kind)
        {
            Text = text;
            Kind = kind;
            Height = 36;
        }

        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (DialogResult != DialogResult.None)
            {
                var f = FindForm();
                if (f != null) f.DialogResult = DialogResult;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Parent != null ? Parent.BackColor : Theme.Bg;
            Color fill, border, fg;
            switch (Kind)
            {
                case ButtonKind.Primary:
                    fill = Pressed ? Theme.AccentPress : (Hover ? Theme.AccentHover : Theme.Accent);
                    border = fill;
                    fg = Color.White;
                    break;
                case ButtonKind.Quiet:
                    fill = Pressed ? Theme.SurfacePress : (Hover ? Theme.SurfaceHover : bg);
                    border = fill;
                    fg = Hover ? Theme.Text : Theme.Text2;
                    break;
                case ButtonKind.Danger:
                    fill = Pressed ? Theme.SurfacePress : (Hover ? Theme.SurfaceHover : bg);
                    border = fill;
                    fg = Theme.Error;
                    break;
                default:
                    fill = Pressed ? Theme.SurfacePress : (Hover ? Theme.SurfaceHover : Theme.Surface);
                    border = Hover ? Theme.LineStrong : Theme.Line;
                    fg = Theme.Text;
                    break;
            }
            if (!Enabled) fg = Theme.Text3;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.Round(r, 6))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (border != fill) using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Theme.UI(9.5f, Kind == ButtonKind.Primary), r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (ShowFocus) Theme.FocusRing(g, ClientRectangle);
        }
    }

    /// <summary>Text box in a rounded dark frame.</summary>
    class Field : Control
    {
        public readonly TextBox Box = new TextBox();

        public Field()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Height = 34;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Surface;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.UI(10f);
            Controls.Add(Box);
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value; }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Box.PreferredHeight;
            Box.SetBounds(11, (Height - h) / 2 + 1, Width - 22, h);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Box.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Box.Focused ? Theme.Accent : Theme.Line)) g.DrawPath(p, path);
            }
        }
    }

    /// <summary>Horizontal slider (used for Digital Vibrance / AMD Saturation).</summary>
    class Slider : HotControl
    {
        int min = 50, max = 100, val = 50;
        bool dragging;
        public int TickStep = 10;
        public event EventHandler ValueChanged;

        public Slider() { Height = 30; }

        public int Minimum { get { return min; } set { min = value; Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; Invalidate(); } }

        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == val) return;
                val = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        int Left0 { get { return 9; } }
        int Right0 { get { return Width - 9; } }
        int XFor(int v) { return Left0 + (int)Math.Round((v - min) * (Right0 - Left0) / (double)(max - min)); }
        int ValueAt(int x) { return min + (int)Math.Round((x - Left0) * (max - min) / (double)(Right0 - Left0)); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            Capture = true;
            Value = ValueAt(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) Value = ValueAt(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= 1; e.Handled = true; return;
                case Keys.Right: case Keys.Up: Value += 1; e.Handled = true; return;
                case Keys.PageDown: Value -= Math.Max(1, TickStep / 2); e.Handled = true; return;
                case Keys.PageUp: Value += Math.Max(1, TickStep / 2); e.Handled = true; return;
                case Keys.Home: Value = min; e.Handled = true; return;
                case Keys.End: Value = max; e.Handled = true; return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cy = Height / 2 - 2, xv = XFor(val);
            using (var p = new Pen(Theme.LineStrong))
                for (int t = min; t <= max; t += Math.Max(1, TickStep)) { int x = XFor(t); g.DrawLine(p, x, cy + 9, x, cy + 12); }
            using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, Left0, cy - 2, Right0 - Left0, 4);
            using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, Left0, cy - 2, xv - Left0, 4);
            int r = (Hover || dragging || Focused) ? 8 : 7;
            using (var b = new SolidBrush(Theme.Text)) g.FillEllipse(b, xv - r, cy - r, r * 2, r * 2);
        }
    }

    /// <summary>Picks one of the monitor's display modes from a dark drop-down list.</summary>
    class ModePicker : HotControl
    {
        public List<Mode> Modes = new List<Mode>();
        Mode selected;
        public event EventHandler SelectedChanged;

        public ModePicker() { Height = 34; }

        public Mode Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        /// <summary>Select w x h @ hz; if the monitor has no such mode, keep it but mark it.</summary>
        public void Select(int w, int h, int hz)
        {
            Selected = Modes.FirstOrDefault(m => m.Same(w, h, hz)) ?? new Mode(w, h, hz) { Unsupported = true };
        }

        void Choose(Mode m)
        {
            selected = m;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            ShowList();
        }

        void ShowList()
        {
            var items = new List<Mode>();
            if (selected != null && selected.Unsupported) items.Add(selected);
            items.AddRange(Modes);
            if (items.Count == 0) return;

            var lb = new ListBox
            {
                BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28, IntegralHeight = false
            };
            foreach (var m in items) lb.Items.Add(m);
            lb.Size = new Size(Width - 2, Math.Min(items.Count * 28, 336));
            lb.DrawItem += (s, ev) =>
            {
                if (ev.Index < 0) return;
                var m = (Mode)lb.Items[ev.Index];
                bool hot = (ev.State & DrawItemState.Selected) != 0;
                using (var b = new SolidBrush(hot ? Theme.SurfaceHover : Theme.Surface)) ev.Graphics.FillRectangle(b, ev.Bounds);
                var runs = new List<Theme.Run>
                {
                    new Theme.Run(m.W + " × " + m.H, Theme.Num(10f), m.Unsupported ? Theme.Error : Theme.Text),
                    new Theme.Run(m.Hz + " Hz", Theme.Num(10f), m.Unsupported ? Theme.Error : Theme.Text2)
                };
                if (m.Unsupported) runs.Add(new Theme.Run("จอไม่มีโหมดนี้", Theme.UI(8.5f), Theme.Error));
                Theme.DrawRuns(ev.Graphics, runs, ev.Bounds.X + 12, ev.Bounds.Y, ev.Bounds.Height, 12);
                if (m == selected)
                {
                    ev.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(Theme.AccentText))
                        ev.Graphics.FillEllipse(b, ev.Bounds.Right - 22, ev.Bounds.Y + ev.Bounds.Height / 2 - 3, 7, 7);
                }
            };

            var host = new ToolStripControlHost(lb) { AutoSize = false, Size = lb.Size, Margin = Padding.Empty, Padding = Padding.Empty };
            var dd = new ToolStripDropDown { Padding = new Padding(1), Renderer = new DarkRenderer(), DropShadowEnabled = false };
            dd.Items.Add(host);
            dd.Closed += (s, ev) => BeginInvoke(new Action(dd.Dispose));

            Action pick = () =>
            {
                var m = lb.SelectedItem as Mode;
                dd.Close();
                if (m != null) Choose(m);
            };
            lb.MouseMove += (s, ev) =>
            {
                int i = lb.IndexFromPoint(ev.Location);
                if (i >= 0 && i != lb.SelectedIndex) lb.SelectedIndex = i;
            };
            lb.MouseUp += (s, ev) => pick();
            lb.KeyDown += (s, ev) =>
            {
                if (ev.KeyCode == Keys.Enter) { pick(); ev.Handled = true; }
                else if (ev.KeyCode == Keys.Escape) { dd.Close(); ev.Handled = true; }
            };
            lb.HandleCreated += (s, ev) => Theme.DarkScrollbars(lb);

            lb.SelectedIndex = Math.Max(0, items.IndexOf(selected));
            dd.Show(this, new Point(1, Height + 2));
            lb.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBg(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            {
                using (var b = new SolidBrush(Pressed ? Theme.SurfacePress : (Hover ? Theme.SurfaceHover : Theme.Surface))) g.FillPath(b, path);
                using (var p = new Pen(Focused ? Theme.Accent : (Hover ? Theme.LineStrong : Theme.Line))) g.DrawPath(p, path);
            }
            if (selected != null)
            {
                Color c = selected.Unsupported ? Theme.Error : Theme.Text;
                var runs = new List<Theme.Run>
                {
                    new Theme.Run(selected.W + " × " + selected.H, Theme.Num(10.5f), c),
                    new Theme.Run("·", Theme.Num(10.5f), Theme.Text3),
                    new Theme.Run(selected.Hz + " Hz", Theme.Num(10.5f), c)
                };
                if (selected.Unsupported) runs.Add(new Theme.Run("จอไม่มีโหมดนี้", Theme.UI(8.5f), Theme.Error));
                Theme.DrawRuns(g, runs, 12, 0, Height, 8);
            }
            int cx = Width - 18, cy = Height / 2;
            using (var pen = new Pen(Theme.Text2, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new Point(cx - 4, cy - 2), new Point(cx, cy + 2), new Point(cx + 4, cy - 2) });
        }
    }

    /// <summary>Little Chomero sticker beside the status message: a grin when it worked, shock when it didn't.</summary>
    class Sticker : Control
    {
        Image image;

        public Sticker()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
        }

        public Image Image
        {
            get { return image; }
            set { image = value; Visible = value != null; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            if (image == null) return;
            double k = Math.Min(Width / (double)image.Width, Height / (double)image.Height);
            int w = (int)Math.Round(image.Width * k), h = (int)Math.Round(image.Height * k);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(image, new Rectangle((Width - w) / 2, (Height - h) / 2, w, h));
        }
    }

    /// <summary>A profile's icon tile as a control (editor).</summary>
    class IconTile : Control
    {
        Preset preset;

        public IconTile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
        }

        public Preset Preset
        {
            get { return preset; }
            set { preset = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.DrawTile(e.Graphics, new Rectangle(0, 0, Width, Height), preset);
        }
    }

    /// <summary>
    /// Main window header: the Chomero artwork fading into the window, the program name,
    /// and what the screen is set to right now.
    /// </summary>
    class Readout : Control
    {
        public Mode Current;
        public int Colour = -1;       // vibrance % (NVIDIA) or saturation (AMD); -1 = unknown
        public Preset ActivePreset;   // profile matching the screen right now (null = none)

        public const int ArtHeight = 170;

        public Readout()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Height = 186;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);

            var art = Theme.Banner;
            if (art != null)
            {
                // Cover the width, keep the picture's proportions, anchor at the top.
                int h = (int)Math.Round(art.Height * (Width / (double)art.Width));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(art, new Rectangle(0, 0, Width, Math.Max(h, ArtHeight)));
                g.PixelOffsetMode = PixelOffsetMode.Default;

                // Fade into the window at the bottom, and darken the left so the name stays readable.
                // (The brush rectangle starts a pixel above the filled area: GDI+ gradients wrap their first row.)
                const int fadeTop = 80;
                using (var fade = new LinearGradientBrush(new Rectangle(0, fadeTop - 1, Width, ArtHeight - fadeTop + 1),
                           Color.FromArgb(0, Theme.Bg), Theme.Bg, LinearGradientMode.Vertical))
                    g.FillRectangle(fade, 0, fadeTop, Width, ArtHeight - fadeTop);
                using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, 0, ArtHeight - 1, Width, Height - ArtHeight + 1);
                using (var shade = new LinearGradientBrush(new Rectangle(-1, 0, 301, Height), Color.FromArgb(170, Theme.Bg),
                           Color.FromArgb(0, Theme.Bg), LinearGradientMode.Horizontal))
                    g.FillRectangle(shade, 0, 100, 300, Height - 100);
            }

            const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, "Competitive Display", Theme.Num(18f, true), new Point(22, Height - 66), Theme.Text, L);
            TextRenderer.DrawText(g, "by Chomero", Theme.Num(10.5f), new Point(24, Height - 34), Theme.AccentText, L);

            // Right side: the screen right now.
            const TextFormatFlags R = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, "จอตอนนี้", Theme.UI(8.5f), new Rectangle(0, Height - 58, Width - 22, 18), Theme.Text2, R);
            if (Current == null)
            {
                TextRenderer.DrawText(g, "อ่านค่าจอไม่ได้", Theme.UI(10f), new Rectangle(0, Height - 38, Width - 22, 22), Theme.Text2, R);
                return;
            }
            var dot = new Theme.Run("·", Theme.Num(11f), Theme.Text3);
            var runs = new List<Theme.Run>
            {
                new Theme.Run(Current.W + " × " + Current.H, Theme.Num(11f, true), Theme.Text), dot,
                new Theme.Run(Current.Hz + " Hz", Theme.Num(11f, true), Theme.Text)
            };
            if (Colour >= 0)
            {
                runs.Add(dot);
                runs.Add(new Theme.Run("สี " + ColorControl.Format(Colour), Theme.UI(10f, true), Theme.Text));
            }
            int w = Theme.RunsWidth(g, runs, 6);
            Theme.DrawRuns(g, runs, Width - 22 - w, Height - 40, 22, 6);
        }
    }

    // =====================================================================
    //  Staying out of the game's way. Everything here changes only this
    //  app's own process (priority, power mode, memory), never the game's.
    // =====================================================================
    static class Lightweight
    {
        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottling info, int size);

        [DllImport("kernel32.dll")]
        static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        [StructLayout(LayoutKind.Sequential)]
        struct PowerThrottling { public uint Version, ControlMask, StateMask; }

        const int ProcessPowerThrottling = 4;
        const uint ThrottleExecutionSpeed = 0x1;

        /// <summary>Below-normal priority: when the game wants the CPU, the game wins.</summary>
        public static void Start()
        {
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        }

        /// <summary>
        /// Hidden in the tray: Windows "efficiency mode" (EcoQoS: low-power cores, low clocks) and
        /// memory handed back to Windows. Window open: normal speed so clicks feel instant.
        /// </summary>
        public static void Background(bool hidden)
        {
            try
            {
                var s = new PowerThrottling { Version = 1, ControlMask = ThrottleExecutionSpeed, StateMask = hidden ? ThrottleExecutionSpeed : 0 };
                SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref s, Marshal.SizeOf(typeof(PowerThrottling)));
            }
            catch { }   // older Windows 10 without this setting: nothing to do
            if (hidden) Trim();
        }

        /// <summary>Give unused memory back to Windows (it comes back by itself if needed).</summary>
        public static void Trim()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }
    }

    // =====================================================================
    //  Main window
    // =====================================================================
    class MainForm : Form
    {
        readonly Config cfg;
        readonly bool preview;
        bool startHidden;     // launched with --tray (Windows startup): stay in the tray until opened

        NotifyIcon tray;
        System.Windows.Forms.Timer timer;
        readonly List<ProfileRow> rows = new List<ProfileRow>();
        readonly List<ToolStripMenuItem> trayItems = new List<ToolStripMenuItem>();
        Readout readout;
        Label lblMsg;
        Sticker sticker;
        bool lastSticker = true;

        Preset watching;      // game we switched to; switch back when its process ends
        Preset lastApplied;   // profile last clicked: shown as the active one when several match the screen
        bool seen;            // its process has been seen running
        DateTime seenAt;      // when it was first seen
        int missing;          // ticks since it disappeared
        bool busy, exiting, trayHintShown;
        int ticks;
        string lastMessage = "";
        bool lastOk = true;

        const int WM_DISPLAYCHANGE = 0x007E;
        public const string AppName = "Competitive Display by Chomero";

        public MainForm(Config cfg, EventWaitHandle showEvent, bool preview, bool startHidden)
        {
            this.cfg = cfg;
            this.preview = preview;
            this.startHidden = startHidden;
            Text = AppName;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UI(9.5f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            Icon = Theme.AppIcon(32);
            ClientSize = new Size(500, 600);
            BuildUi();

            if (!preview)
            {
                tray = new NotifyIcon();
                tray.Icon = Theme.AppIcon(16);
                tray.Text = AppName;
                tray.Visible = true;
                tray.DoubleClick += (s, e) => ShowMain();
                tray.BalloonTipClicked += (s, e) => ShowMain();
                BuildTrayMenu();

                // Runs only while the window is open or a game is being watched (see UpdateTimer).
                timer = new System.Windows.Forms.Timer();
                timer.Interval = 2000;
                timer.Tick += OnTick;

                if (showEvent != null)
                {
                    var t = new Thread(() =>
                    {
                        while (true)
                        {
                            showEvent.WaitOne();
                            try { BeginInvoke(new Action(ShowMain)); } catch { }
                        }
                    });
                    t.IsBackground = true;
                    t.Start();
                }
            }
            RefreshStatus();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                // First show from Application.Run: create the window but keep it hidden (tray only).
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
            if (!preview)
            {
                UpdateTimer();
                Lightweight.Background(!value);
            }
        }

        /// <summary>
        /// The 2-second check only runs while it has work: the window is open (keep the readout fresh)
        /// or a game is being watched (switch back when it closes). Otherwise nothing wakes up at all.
        /// </summary>
        void UpdateTimer()
        {
            if (timer != null) timer.Enabled = Visible || watching != null;
        }

        // ---------- layout ----------
        void BuildUi()
        {
            SuspendLayout();
            Controls.Clear();
            rows.Clear();
            int W = ClientSize.Width, x = 24, w = W - 48, gx = 12, gw = W - 24, y = 0;
            const int RowH = ProfileRow.RowHeight, MaxVisible = 4;

            readout = new Readout();
            readout.SetBounds(0, 0, W, 186);
            Controls.Add(readout);
            y += 186 + 12;

            Controls.Add(Theme.Section("โปรไฟล์เกม", x, y));
            y += 24;
            if (cfg.Games.Count > 0)
            {
                // Many games: the list scrolls (half a row peeks out so it's clear there's more)
                // instead of making the window taller than the screen.
                bool scrolls = cfg.Games.Count > MaxVisible;
                int listH = scrolls ? MaxVisible * RowH + RowH / 2 : cfg.Games.Count * RowH;
                var list = new Panel { AutoScroll = scrolls, BackColor = Theme.Bg };
                list.SetBounds(gx, y, gw, listH);
                if (scrolls) list.HandleCreated += (s, e) => Theme.DarkScrollbars(list);
                int rw = scrolls ? gw - SystemInformation.VerticalScrollBarWidth - 4 : gw;
                for (int i = 0; i < cfg.Games.Count; i++)
                {
                    var p = cfg.Games[i];
                    var row = new ProfileRow { Preset = p, Title = p.Name, First = i == 0, Last = i == cfg.Games.Count - 1 };
                    row.SetBounds(0, i * RowH, rw, RowH);
                    row.Click += async (s, e) => await ApplyPreset(p, true);
                    list.Controls.Add(row);
                    rows.Add(row);
                }
                Controls.Add(list);
                y += listH;
            }
            if (cfg.Games.Count == 0)
            {
                Controls.Add(new Label
                {
                    Text = "ยังไม่มีโปรไฟล์เกม  ·  เพิ่มได้ที่ \"แก้ไขโปรไฟล์\"", ForeColor = Theme.Text2, Font = Theme.UI(9.5f),
                    AutoSize = true, Location = new Point(x - 2, y + 4)
                });
                y += 32;
            }

            y += 16;
            Controls.Add(Theme.Section("หลังเล่นเสร็จ", x, y));
            y += 24;
            var normalRow = AddRow(cfg.Normal, "ค่าปกติ", gx, y, gw, true, true);
            normalRow.Click += async (s, e) => await ApplyPreset(cfg.Normal, false);
            y += RowH + 22;

            AddOption("กดโปรไฟล์เกมแล้วเปิดเกมให้ด้วย", cfg.LaunchGame, x, ref y, v => { cfg.LaunchGame = v; SaveConfig(); UpdateHints(); });
            AddOption("ปิดเกมแล้วคืนค่าปกติให้อัตโนมัติ", cfg.AutoRestore, x, ref y, v => { cfg.AutoRestore = v; SaveConfig(); });
            AddOption("กด X แล้วซ่อนไว้ที่ไอคอนมุมขวาล่าง", cfg.CloseToTray, x, ref y, v => { cfg.CloseToTray = v; SaveConfig(); });
            AddOption("เปิดพร้อม Windows", !preview && Startup.IsEnabled(), x, ref y, v =>
            {
                if (preview) return;
                try
                {
                    Startup.Set(v);
                    SetMessage(v ? "ตั้งให้เปิดพร้อม Windows แล้ว" : "ยกเลิกการเปิดพร้อม Windows แล้ว", false);
                }
                catch (Exception ex) { SetMessage("ตั้งค่าเปิดพร้อม Windows ไม่ได้: " + ex.Message, true); }
            });

            y += 18;
            Controls.Add(new Panel { BackColor = Theme.Line, Location = new Point(gx, y), Size = new Size(gw, 1) });
            y += 16;

            sticker = new Sticker();
            sticker.SetBounds(x - 6, y - 7, 48, 50);
            Controls.Add(sticker);
            lblMsg = new Label
            {
                AutoSize = false, Location = new Point(x + 46, y), Size = new Size(w - 150 - 48, 36),
                ForeColor = Theme.Text2, Font = Theme.UI(9f), TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(lblMsg);
            SetMessage(lastMessage, !lastOk, lastSticker);

            var btnEdit = new FlatButton("แก้ไขโปรไฟล์", ButtonKind.Normal);
            btnEdit.SetBounds(gx + gw - 128, y, 128, 36);
            btnEdit.Click += (s, e) => OpenEditor();
            Controls.Add(btnEdit);
            y += 36 + 20;

            ClientSize = new Size(W, y);
            UpdateHints();
            ResumeLayout();
        }

        ProfileRow AddRow(Preset p, string title, int x, int y, int w, bool first, bool last)
        {
            var row = new ProfileRow { Preset = p, Title = title, First = first, Last = last };
            row.SetBounds(x, y, w, ProfileRow.RowHeight);
            Controls.Add(row);
            rows.Add(row);
            return row;
        }

        void AddOption(string text, bool value, int x, ref int y, Action<bool> changed)
        {
            var c = new CheckRow { Text = text, Checked = value };
            c.SetBounds(x, y, ClientSize.Width - 2 * x, 28);
            c.CheckedChanged += (s, e) => changed(c.Checked);
            Controls.Add(c);
            y += 30;
        }

        void UpdateHints()
        {
            foreach (var r in rows)
            {
                r.Hint = (!r.Preset.IsNormal && cfg.LaunchGame && r.Preset.CanLaunch) ? "กดแล้วเปิดเกมให้ด้วย" : "";
                r.Invalidate();
            }
        }

        void BuildTrayMenu()
        {
            if (tray == null) return;
            trayItems.Clear();
            var menu = new ContextMenuStrip
            {
                Renderer = new DarkRenderer(), Font = Theme.UI(9.5f), ShowImageMargin = true, ShowCheckMargin = false,
                ImageScalingSize = new Size(20, 20)
            };
            foreach (var g in cfg.Games.Concat(new[] { cfg.Normal }))
            {
                var p = g;
                var item = new ToolStripMenuItem(p.IsNormal ? "ค่าปกติ" : p.Name)
                {
                    Tag = p,
                    Image = Theme.TileBitmap(p, 20),
                    ShortcutKeyDisplayString = p.Width + "×" + p.Height + "  " + p.Hz + "Hz  สี " + ColorControl.Format(p),
                    ShowShortcutKeys = true,
                    Padding = new Padding(0, 3, 0, 3)
                };
                item.Click += async (s, e) =>
                {
                    await ApplyPreset(p, !p.IsNormal);
                    BalloonIfHidden(p.IsNormal ? "ค่าปกติ" : p.Name);
                };
                if (p.IsNormal) menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(item);
                trayItems.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("เปิดหน้าต่าง", null, (s, e) => ShowMain()));
            menu.Items.Add(new ToolStripMenuItem("ออกจากโปรแกรม", null, (s, e) => ExitApp()));
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        // ---------- actions ----------
        async Task ApplyPreset(Preset p, bool allowLaunch)
        {
            if (busy) return;
            busy = true;
            string name = p.IsNormal ? "ค่าปกติ" : p.Name;
            SetMessage("กำลังเปลี่ยนเป็น " + name + "…", false, false);
            var problems = new List<string>();
            bool launched = false;
            try
            {
                string dev = Display.PrimaryDevice();

                int r = Display.Apply(dev, p.Width, p.Height, p.Hz, false);
                if (r != Display.OK)
                    problems.Add("ขนาดจอ " + p.Width + "×" + p.Height + " " + p.Hz + "Hz: " + Display.ErrorText(r));
                else
                    await Task.Delay(700);   // let the driver settle before touching colour

                if (!ColorControl.Apply(dev, p))
                    problems.Add(ColorControl.Title + ": " + ColorControl.Error);
                else
                {
                    await Task.Delay(500);
                    KeepColour(p);
                }

                lastApplied = p;
                if (p.IsNormal) watching = null;
                else
                {
                    watching = p;
                    seen = GameProcesses.IsRunning(p);
                    seenAt = DateTime.Now;
                    missing = 0;
                }

                if (allowLaunch && cfg.LaunchGame && p.CanLaunch && !GameProcesses.IsRunning(p))
                {
                    try { Launch(p); launched = true; }
                    catch (Exception ex) { problems.Add("เปิดเกมไม่ได้: " + ex.Message); }
                }
            }
            catch (Exception ex) { problems.Add(ex.Message); }
            finally { busy = false; UpdateTimer(); }

            RefreshStatus();
            lastOk = problems.Count == 0;
            if (lastOk)
                SetMessage("เปลี่ยนเป็น " + name + " แล้ว" + (launched ? "  ·  กำลังเปิดเกม" : "") + "  ·  " + DateTime.Now.ToString("HH:mm"), false);
            else
                SetMessage(string.Join("\n", problems), true);
        }

        static void Launch(Preset p)
        {
            string target = p.LaunchPath.Trim().Trim('"');
            var psi = new ProcessStartInfo(target, p.LaunchArgs ?? "");
            psi.UseShellExecute = true;
            if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(target);
            Process.Start(psi);
        }

        async void OnTick(object sender, EventArgs e)
        {
            ticks++;
            if (busy) return;
            var w = watching;
            if (w != null)
            {
                if (GameProcesses.IsRunning(w))
                {
                    if (!seen) { seen = true; seenAt = DateTime.Now; }
                    missing = 0;
                    // Some drivers reset colour while a game starts up; re-check only during the first
                    // half minute, then leave everything alone while you play.
                    bool settling = (DateTime.Now - seenAt).TotalSeconds < 30;
                    if (settling && ticks % 2 == 0) KeepColour(w);
                    // While you play with the window closed, look in half as often.
                    timer.Interval = settling || Visible ? 2000 : 4000;
                }
                else if (seen)
                {
                    timer.Interval = 2000;   // looks closed: confirm quickly
                    if (++missing >= 3)
                    {
                        watching = null;
                        seen = false;
                        UpdateTimer();
                        if (cfg.AutoRestore)
                        {
                            await ApplyPreset(cfg.Normal, false);
                            if (tray != null)
                                tray.ShowBalloonTip(3000, AppName, "ปิด " + w.Name + " แล้ว คืนค่าปกติให้แล้ว",
                                    lastOk ? ToolTipIcon.Info : ToolTipIcon.Warning);
                        }
                    }
                }
            }
            if (Visible && ticks % 3 == 0) RefreshStatus();
        }

        static void KeepColour(Preset p)
        {
            string dev = Display.PrimaryDevice();
            int now;
            if (ColorControl.Get(dev, out now) && !ColorControl.Matches(now, p)) ColorControl.Apply(dev, p);
        }

        void RefreshStatus()
        {
            if (readout == null) return;
            string dev = Display.PrimaryDevice();
            Mode cur = Display.Current(dev);
            int colour;
            bool hasColour = ColorControl.Get(dev, out colour);
            Func<Preset, bool> matches = p => cur != null && cur.Same(p.Width, p.Height, p.Hz) && (!hasColour || ColorControl.Matches(colour, p));
            // Several profiles can have the same settings (a game left at the normal resolution and colour).
            // Mark only one: the profile last clicked, else "normal", else the first game that matches.
            var matching = cfg.Games.Concat(new[] { cfg.Normal }).Where(matches).ToList();
            Preset active = lastApplied != null && matching.Contains(lastApplied) ? lastApplied
                          : matching.Contains(cfg.Normal) ? cfg.Normal
                          : matching.FirstOrDefault();
            readout.Current = cur;
            readout.Colour = hasColour ? colour : -1;
            readout.ActivePreset = active;
            readout.Invalidate();

            foreach (var r in rows)
            {
                bool a = r.Preset == active;
                if (a != r.Active) { r.Active = a; r.Invalidate(); }
            }
            foreach (var item in trayItems)
            {
                item.Font = Theme.UI(9.5f, item.Tag == active);
            }
        }

        /// <param name="showSticker">false for "working on it" messages: the sticker is for results.</param>
        void SetMessage(string text, bool error, bool showSticker = true)
        {
            lastMessage = text;
            lastSticker = showSticker;
            if (lblMsg == null) return;
            lblMsg.Text = text;
            lblMsg.ForeColor = error ? Theme.Error : Theme.Text2;
            if (sticker != null)
                sticker.Image = (showSticker && text.Length > 0) ? Theme.Art(error ? "sticker-error.png" : "sticker-ok.png") : null;
        }

        /// <summary>For --snapshot only: show what a result message looks like.</summary>
        public void DemoMessage(bool ok)
        {
            if (ok) SetMessage("เปลี่ยนเป็น VALORANT แล้ว  ·  20:15", false);
            else SetMessage("ขนาดจอ 1720×1080 144Hz: จอนี้ไม่มีโหมดนี้", true);
        }

        void BalloonIfHidden(string title)
        {
            if (tray != null && !Visible && lastMessage.Length > 0)
                tray.ShowBalloonTip(2500, title, lastMessage, lastOk ? ToolTipIcon.Info : ToolTipIcon.Warning);
        }

        void SaveConfig()
        {
            if (preview) return;
            try { cfg.Save(); }
            catch (Exception ex) { SetMessage("บันทึกการตั้งค่าไม่ได้: " + ex.Message, true); }
        }

        void OpenEditor()
        {
            using (var ed = new EditorForm(cfg))
            {
                if (ed.ShowDialog(this) != DialogResult.OK) return;
            }
            lastOk = true;
            lastMessage = "บันทึกโปรไฟล์แล้ว";
            BuildUi();
            BuildTrayMenu();
            RefreshStatus();
        }

        void ShowMain()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            RefreshStatus();
        }

        void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DISPLAYCHANGE && IsHandleCreated) BeginInvoke(new Action(RefreshStatus));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!preview && !exiting && cfg.CloseToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!trayHintShown && tray != null)
                {
                    trayHintShown = true;
                    tray.ShowBalloonTip(3000, AppName,
                        "ยังทำงานอยู่ที่ไอคอนมุมขวาล่าง ดับเบิลคลิกเพื่อเปิด คลิกขวาเพื่อเลือกโปรไฟล์หรือออก", ToolTipIcon.Info);
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (timer != null) timer.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            base.OnFormClosed(e);
        }
    }

    // =====================================================================
    //  Profile editor
    // =====================================================================
    class EditorForm : Form
    {
        readonly Config cfg;
        readonly List<Preset> items = new List<Preset>();
        readonly string dev;
        readonly ListBox list;
        readonly IconTile iconTile;
        readonly FlatButton btnIcon, btnIconAuto;
        readonly Field fldName, fldProc, fldPath, fldArgs;
        readonly Label capName, normalTitle, normalNote, lblVib;
        readonly ModePicker picker;
        readonly Slider slider;
        readonly FlatButton btnDelete, btnBrowse;
        readonly List<Control> gameOnly = new List<Control>();
        int selected = -1;
        bool loading;

        const int SideW = 236;

        public EditorForm(Config cfg)
        {
            this.cfg = cfg;
            dev = Display.PrimaryDevice();
            items.Add(cfg.Normal.Clone());
            foreach (var g in cfg.Games) items.Add(g.Clone());

            Text = "แก้ไขโปรไฟล์";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UI(9.5f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            DoubleBuffered = true;
            Icon = Theme.AppIcon(32);
            ClientSize = new Size(724, 584);

            // ----- left: profile list -----
            Controls.Add(Theme.Section("โปรไฟล์", 26, 24));
            list = new ListBox
            {
                BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Text,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 46, IntegralHeight = false
            };
            list.SetBounds(14, 48, SideW - 28, 460);
            foreach (var p in items) list.Items.Add(p);
            list.DrawItem += DrawListItem;
            list.SelectedIndexChanged += (s, e) => SelectItem(list.SelectedIndex);
            list.HandleCreated += (s, e) => Theme.DarkScrollbars(list);
            Controls.Add(list);

            var btnAdd = new FlatButton("+  เพิ่มเกม", ButtonKind.Quiet);
            btnAdd.SetBounds(14, 530, SideW - 28, 36);
            btnAdd.Click += (s, e) => AddGame();
            Controls.Add(btnAdd);

            // ----- right: details -----
            int x = SideW + 24, w = ClientSize.Width - x - 26, y = 24;

            iconTile = new IconTile();
            iconTile.SetBounds(x, y, 76, 76);
            Controls.Add(iconTile);

            int nx = x + 96, nw = w - 96;
            capName = Theme.Caption("ชื่อโปรไฟล์", nx, y);
            Controls.Add(capName);
            fldName = new Field();
            fldName.SetBounds(nx, y + 22, nw, 34);
            fldName.Box.TextChanged += (s, e) =>
            {
                if (loading || selected <= 0) return;
                items[selected].Name = fldName.Text;
                list.Invalidate();
                iconTile.Invalidate();
            };
            Controls.Add(fldName);

            btnIcon = new FlatButton("เปลี่ยนไอคอน", ButtonKind.Quiet);
            btnIcon.SetBounds(nx - 10, y + 62, 112, 28);
            btnIcon.Click += (s, e) => PickIcon();
            Controls.Add(btnIcon);
            btnIconAuto = new FlatButton("ใช้ไอคอนของเกม", ButtonKind.Quiet);
            btnIconAuto.SetBounds(nx + 106, y + 62, 126, 28);
            btnIconAuto.Click += (s, e) =>
            {
                if (selected <= 0) return;
                items[selected].IconPath = "";
                RefreshIcon();
            };
            Controls.Add(btnIconAuto);

            normalTitle = new Label { Text = "ค่าปกติ", Font = Theme.UI(14f, true), ForeColor = Theme.Text, AutoSize = true, Location = new Point(nx - 2, y + 8) };
            normalNote = new Label { Text = "ค่าที่จะกลับไปใช้หลังเล่นเสร็จ", Font = Theme.UI(9f), ForeColor = Theme.Text2, AutoSize = true, Location = new Point(nx - 1, y + 44) };
            Controls.Add(normalTitle);
            Controls.Add(normalNote);
            y += 106;

            Controls.Add(Theme.Caption("ความละเอียดและรีเฟรชเรต", x, y));
            picker = new ModePicker();
            picker.Modes = Display.Modes(dev).Where(m => m.W >= 800).ToList();
            picker.SetBounds(x, y + 22, w - 140, 34);
            picker.SelectedChanged += (s, e) => UpdatePreview();
            Controls.Add(picker);
            var btnCurrent = new FlatButton("ใช้ค่าจอตอนนี้", ButtonKind.Normal);
            btnCurrent.SetBounds(x + w - 128, y + 21, 128, 36);
            btnCurrent.Click += (s, e) =>
            {
                var cur = Display.Current(dev);
                if (cur != null) { picker.Select(cur.W, cur.H, cur.Hz); UpdatePreview(); }
            };
            Controls.Add(btnCurrent);
            y += 74;

            Controls.Add(Theme.Caption(ColorControl.Title, x, y));
            lblVib = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Font = Theme.Num(13f, true), ForeColor = Theme.Text };
            lblVib.SetBounds(x + w - 80, y - 6, 80, 28);
            Controls.Add(lblVib);
            slider = new Slider { Minimum = ColorControl.Min, Maximum = ColorControl.Max, TickStep = ColorControl.TickStep };
            slider.SetBounds(x - 8, y + 24, w + 16, 30);
            slider.ValueChanged += (s, e) => { lblVib.Text = ColorControl.Format(slider.Value); UpdatePreview(); };
            Controls.Add(slider);
            Controls.Add(new Label
            {
                Text = ColorControl.Hint,
                ForeColor = Theme.Text3, Font = Theme.UI(8.5f), AutoSize = true, Location = new Point(x - 2, y + 58)
            });
            y += 92;

            var sep = new Panel { BackColor = Theme.Line, Location = new Point(x, y), Size = new Size(w, 1) };
            Controls.Add(sep);
            gameOnly.Add(sep);
            y += 18;

            fldProc = AddGameField("ชื่อโปรเซสของเกม  ·  ใช้เช็กว่าเกมปิดแล้ว", x, ref y, w);
            fldPath = AddGameField("เปิดเกมด้วย (เว้นว่างได้)", x, ref y, w - 96);
            btnBrowse = new FlatButton("เลือกไฟล์", ButtonKind.Normal);
            btnBrowse.SetBounds(x + w - 88, y - 46, 88, 36);
            btnBrowse.Click += (s, e) => Browse();
            Controls.Add(btnBrowse);
            gameOnly.Add(btnBrowse);
            fldArgs = AddGameField("ค่าเพิ่มเติมตอนเปิดเกม (arguments)", x, ref y, w);

            // ----- footer -----
            btnDelete = new FlatButton("ลบโปรไฟล์นี้", ButtonKind.Danger);
            btnDelete.SetBounds(x - 10, 530, 116, 36);
            btnDelete.Click += (s, e) => DeleteGame();
            Controls.Add(btnDelete);

            var btnSave = new FlatButton("บันทึก", ButtonKind.Primary);
            btnSave.SetBounds(x + w - 110, 530, 110, 36);
            btnSave.Click += (s, e) => SaveAndClose();
            Controls.Add(btnSave);

            var btnCancel = new FlatButton("ยกเลิก", ButtonKind.Quiet) { DialogResult = DialogResult.Cancel };
            btnCancel.SetBounds(x + w - 110 - 100, 530, 92, 36);
            Controls.Add(btnCancel);
            CancelButton = btnCancel;

            list.SelectedIndex = items.Count > 1 ? 1 : 0;
        }

        public void ShowProfile(int index)
        {
            if (index >= 0 && index < items.Count) list.SelectedIndex = index;
        }

        Field AddGameField(string caption, int x, ref int y, int w)
        {
            var cap = Theme.Caption(caption, x, y);
            Controls.Add(cap);
            gameOnly.Add(cap);
            var f = new Field();
            f.SetBounds(x, y + 22, w, 34);
            Controls.Add(f);
            gameOnly.Add(f);
            y += 68;
            return f;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var b = new SolidBrush(Theme.Line)) e.Graphics.FillRectangle(b, SideW, 0, 1, ClientSize.Height);
        }

        void DrawListItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= items.Count) return;
            var g = e.Graphics;
            var p = items[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, e.Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (sel)
            {
                var r = new Rectangle(e.Bounds.X, e.Bounds.Y + 2, e.Bounds.Width - 1, e.Bounds.Height - 4);
                using (var path = Theme.Round(r, 6))
                using (var b = new SolidBrush(Theme.Surface))
                    g.FillPath(b, path);
            }
            Theme.DrawTile(g, new Rectangle(e.Bounds.X + 10, e.Bounds.Y + (e.Bounds.Height - 30) / 2, 30, 30), p);
            string text = p.IsNormal ? "ค่าปกติ" : (p.Name.Trim().Length > 0 ? p.Name : "ไม่มีชื่อ");
            TextRenderer.DrawText(g, text, Theme.For(text, 10.5f, sel),
                new Rectangle(e.Bounds.X + 52, e.Bounds.Y, e.Bounds.Width - 58, e.Bounds.Height), sel ? Theme.Text : Theme.Text2,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        void SelectItem(int i)
        {
            if (loading) return;
            Commit();
            selected = i;
            if (i < 0 || i >= items.Count) return;
            var p = items[i];
            loading = true;

            bool game = !p.IsNormal;
            SuspendLayout();
            capName.Visible = fldName.Visible = game;
            normalTitle.Visible = normalNote.Visible = !game;
            foreach (var c in gameOnly) c.Visible = game;
            btnDelete.Visible = btnIcon.Visible = game;
            ResumeLayout();
            RefreshIcon();

            fldName.Text = game ? p.Name : "";
            fldProc.Text = game ? p.ProcessName : "";
            fldPath.Text = game ? p.LaunchPath : "";
            fldArgs.Text = game ? p.LaunchArgs : "";
            picker.Select(p.Width, p.Height, p.Hz);
            slider.Value = Config.Clamp(ColorControl.ValueOf(p), ColorControl.Min, ColorControl.Max);
            lblVib.Text = ColorControl.Format(slider.Value);

            loading = false;
            UpdatePreview();
        }

        void UpdatePreview()
        {
            if (!loading && selected >= 0 && selected < items.Count)
            {
                Commit();
                list.Invalidate();
            }
        }

        void RefreshIcon()
        {
            if (selected < 0 || selected >= items.Count) return;
            var p = items[selected];
            iconTile.Preset = p;
            btnIconAuto.Visible = !p.IsNormal && !string.IsNullOrWhiteSpace(p.IconPath);
            list.Invalidate();
        }

        void PickIcon()
        {
            if (selected <= 0) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "เลือกไอคอนของโปรไฟล์";
                dlg.Filter = "ไอคอนหรือรูป (*.ico;*.exe;*.png;*.jpg)|*.ico;*.exe;*.png;*.jpg;*.jpeg|ทุกไฟล์ (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                items[selected].IconPath = dlg.FileName;
            }
            RefreshIcon();
        }

        void Commit()
        {
            if (selected < 0 || selected >= items.Count) return;
            var p = items[selected];
            if (!p.IsNormal)
            {
                string n = fldName.Text.Trim();
                p.Name = n.Length > 0 ? n : "เกม";
                p.ProcessName = fldProc.Text.Trim();
                p.LaunchPath = fldPath.Text.Trim();
                p.LaunchArgs = fldArgs.Text.Trim();
            }
            var m = picker.Selected;
            if (m != null) { p.Width = m.W; p.Height = m.H; p.Hz = m.Hz; }
            ColorControl.SetValue(p, slider.Value);
        }

        void AddGame()
        {
            Commit();
            var cur = Display.Current(dev) ?? new Mode(1920, 1080, 60);
            var p = new Preset { Name = "เกมใหม่", Width = cur.W, Height = cur.H, Hz = cur.Hz };
            items.Add(p);
            list.Items.Add(p);
            list.SelectedIndex = items.Count - 1;
            fldName.Box.Focus();
            fldName.Box.SelectAll();
        }

        void DeleteGame()
        {
            if (selected <= 0) return;
            if (MessageBox.Show(this, "ลบโปรไฟล์ \"" + items[selected].Name + "\" ?", "ยืนยันการลบ",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int i = selected;
            selected = -1;
            items.RemoveAt(i);
            loading = true;
            list.Items.RemoveAt(i);
            loading = false;
            list.SelectedIndex = Math.Min(i, items.Count - 1);
        }

        void Browse()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "เลือกไฟล์สำหรับเปิดเกม";
                dlg.Filter = "โปรแกรม (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|ทุกไฟล์ (*.*)|*.*";
                dlg.DereferenceLinks = false;
                if (dlg.ShowDialog(this) == DialogResult.OK) fldPath.Text = dlg.FileName;
            }
        }

        void SaveAndClose()
        {
            Commit();
            var oldNormal = cfg.Normal;
            var oldGames = cfg.Games;
            cfg.Normal = items[0];
            cfg.Games = items.Skip(1).ToList();
            try { cfg.Save(); }
            catch (Exception ex)
            {
                cfg.Normal = oldNormal;
                cfg.Games = oldGames;
                MessageBox.Show(this, "บันทึกไม่ได้: " + ex.Message, MainForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
