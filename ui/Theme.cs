using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace FastSeed;

/// <summary>Tema oscuro: colores y controles dibujados a mano para que no se vea "Windows clasico".</summary>
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(14, 16, 24);
    public static readonly Color Card = Color.FromArgb(24, 28, 40);
    public static readonly Color CardBorder = Color.FromArgb(40, 46, 66);
    public static readonly Color Input = Color.FromArgb(14, 17, 26);
    public static readonly Color InputBorder = Color.FromArgb(52, 60, 84);
    public static readonly Color Text = Color.FromArgb(230, 233, 242);
    public static readonly Color Muted = Color.FromArgb(136, 146, 170);
    public static readonly Color Gold = Color.FromArgb(240, 190, 80);
    public static readonly Color GoldHover = Color.FromArgb(255, 208, 110);
    public static readonly Color Blue = Color.FromArgb(88, 140, 255);
    public static readonly Color Secondary = Color.FromArgb(40, 46, 66);
    public static readonly Color SecondaryHover = Color.FromArgb(54, 62, 88);
    public static readonly Color Ok = Color.FromArgb(62, 207, 142);
    public static readonly Color Warn = Color.FromArgb(240, 180, 41);
    public static readonly Color Err = Color.FromArgb(255, 99, 99);
    public static readonly Color Selection = Color.FromArgb(44, 58, 98);

    /// <summary>Text size chosen by the user (A- / A+), on top of the Windows display scale. Must stay above the fonts.</summary>
    public static readonly float[] ZoomSteps = { 0.9f, 1f, 1.1f, 1.25f, 1.4f, 1.6f, 1.8f, 2f };
    public static float Zoom { get; private set; } = SavedZoom();

    public static Font Base, Bold, Title, Big, Small, Mono;
    static Theme() => MakeFonts();

    static void MakeFonts()
    {
        Base = Make("Segoe UI", 10f);
        Bold = Make("Segoe UI Semibold", 10f);
        Title = Make("Segoe UI Semibold", 11f);
        Big = Make("Segoe UI Semibold", 13f);
        Small = Make("Segoe UI", 9f);
        Mono = Make("Cascadia Mono", 9f);
    }

    /// <summary>Changes the text size: resizes the open windows in place, without building them again.</summary>
    public static void SetZoom(float zoom)
    {
        var change = zoom / Zoom;
        Zoom = zoom;
        MakeFonts();
        foreach (var f in designs.Select(d => d.Key).ToList())
            if (!f.IsDisposed && f.IsHandleCreated) Rescale(f, change);
    }

    // What each control measures at 100 %, noted before the first scaling. Every later change starts from
    // here, so going back and forth never piles up rounding errors.
    sealed record Design(Control Control, Size Size, Padding Margin, Padding Padding, float[] Columns, int Splitter);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, List<Design>> designs = new();

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, List<Action>> fits = new();

    static void Note(Control c, List<Design> list)
    {
        c.Font = new Font(c.Font, c.Font.Style);   // its own: an inherited one can go stale after a change of monitor
        list.Add(new Design(c, c.Size, c.Margin, c.Padding,
            (c as TableLayoutPanel)?.ColumnStyles.Cast<ColumnStyle>().Select(s => s.SizeType == SizeType.Absolute ? s.Width : -1).ToArray(),
            (c as SplitContainer)?.SplitterWidth ?? 0));
        foreach (Control child in c.Controls) Note(child, list);
    }

    static void Rescale(Form f, float fontChange)
    {
        if (!designs.TryGetValue(f, out var list)) return;
        static Padding P(Control c, Padding p) => new(Px(c, p.Left), Px(c, p.Top), Px(c, p.Right), Px(c, p.Bottom));
        SendMessage(f.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
        try
        {
            foreach (var d in list) d.Control.SuspendLayout();
            foreach (var d in list)
            {
                var c = d.Control;
                if (fontChange != 1) c.Font = new Font(c.Font.FontFamily, c.Font.Size * fontChange, c.Font.Style, c.Font.Unit);
                if (c == f) continue;
                c.Margin = new Padding(1000);   // a real change, so containers forget the sizes they had cached
                c.Margin = P(c, d.Margin);
                c.Padding = P(c, d.Padding);
                if (d.Columns != null)
                    for (var i = 0; i < d.Columns.Length; i++)
                        if (d.Columns[i] >= 0) ((TableLayoutPanel)c).ColumnStyles[i].Width = Px(c, (int)d.Columns[i]);
                if (c is SplitContainer s) s.SplitterWidth = Math.Max(1, Px(c, d.Splitter));
                if (!c.AutoSize && c.Dock != DockStyle.Fill && c is not (SplitterPanel or TextBoxBase or ScrollBar))
                {
                    if (c.Dock is DockStyle.None or DockStyle.Left or DockStyle.Right && c is not Field) c.Width = Px(c, d.Size.Width);
                    if (c.Dock is DockStyle.None or DockStyle.Top or DockStyle.Bottom) c.Height = Px(c, d.Size.Height);
                }
                (c as IScaled)?.Rescaled();
            }
            // From the outside in, once per container: twice as fast as resuming them one by one.
            foreach (var d in list) d.Control.ResumeLayout(false);
            foreach (var d in list) if (d.Control.Controls.Count > 0) d.Control.PerformLayout();
            foreach (var d in list)
                if (fits.TryGetValue(d.Control, out var actions)) actions.ForEach(a => a());
            f.PerformLayout();
        }
        finally
        {
            SendMessage(f.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
            f.Invalidate(true);
            f.Update();
        }
    }

    /// <summary>Keeps a window invisible (but fully laid out and painted) until it is ready to be seen.</summary>
    public static void Cloak(Form f, bool on)
    {
        var v = on ? 1 : 0;
        try { DwmSetWindowAttribute(f.Handle, 13 /* DWMWA_CLOAK */, ref v, 4); } catch { }
    }

    public static Font Make(string family, float points) => new(family, points * Zoom);

    static float SavedZoom() =>
        int.TryParse(Engine.SavedSetting("zoom"), out var z) ? Math.Clamp(z, 90, 200) / 100f : 1f;

    /// <summary>Pixels of the 100 % design converted to this control's monitor scale and text size.</summary>
    public static int Px(Control c, int px) => (int)Math.Round(px * c.DeviceDpi / 96.0 * Zoom);

    /// <summary>
    /// Last step when building a window: scales every size, margin and column (written for 100 %) to the
    /// Windows display scale and the text size, and keeps the window inside the screen.
    /// Without this only the fonts grow and the text gets cut off on 4K monitors.
    /// </summary>
    /// <param name="live">The window can change its text size, or go to a monitor with another scale, while open.</param>
    public static void Prepare(Form f, bool live = false)
    {
        Size want = f.Size, min = f.MinimumSize;
        Shrink(f);
        if (live)
        {
            var startDpi = f.DeviceDpi;
            var list = new List<Design>();
            Note(f, list);
            designs.Add(f, list);
            // Windows scales a minimum size on every change of monitor and pushes the window back onto the
            // other one, over and over. The window applies its own when the user drags its border.
            f.MinimumSize = Size.Empty;
            // Once Windows has finished its own scaling. At start-up it can also happen, without this event.
            f.DpiChanged += (_, _) => f.BeginInvoke(() => Rescale(f, 1));
            f.Shown += (_, _) => { if (f.DeviceDpi != startDpi) Rescale(f, 1); };
        }
        f.AutoScaleDimensions = new SizeF(96f / Zoom, 96f / Zoom);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.PerformAutoScale();
        // Each monitor can have its own scale: the final size is set once Windows has placed the window on one.
        if (!f.AutoSize) f.Load += (_, _) =>
        {
            if (f.WindowState != FormWindowState.Normal) return;
            var area = Screen.FromControl(f).WorkingArea;
            Size Fit(Size s) => new(Math.Min(Px(f, s.Width), area.Width - 20), Math.Min(Px(f, s.Height), area.Height - 20));
            if (!live) f.MinimumSize = Fit(min);
            f.Size = Fit(want);
            var around = f.Owner is { WindowState: not FormWindowState.Minimized } o ? o.Bounds : area;
            f.Location = new Point(
                Math.Clamp(around.X + (around.Width - f.Width) / 2, area.X, area.Right - f.Width),
                Math.Clamp(around.Y + (around.Height - f.Height) / 2, area.Y, area.Bottom - f.Height));
        };
        ClickToUnfocus.Install();
    }

    // Auto-sized panels must also shrink: by default they never get smaller than Windows' initial 200x100.
    static void Shrink(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Panel { AutoSize: true } p) p.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Shrink(c);
        }
    }

    /// <summary>Keeps a wrapping label as wide as its container (up to a comfortable reading width).</summary>
    public static void FitWidth(Label label, Control host, Func<int> width)
    {
        void Fit()
        {
            var w = Math.Clamp(width(), 80, Px(host, 760));
            if (label.MaximumSize.Width != w) label.MaximumSize = new Size(w, 0);
        }
        host.SizeChanged += (_, _) => Fit();
        fits.GetOrCreateValue(host).Add(Fit);   // and once per change of scale (see Rescale)
        host.HandleCreated += (_, _) => Fit();
    }

    /// <summary>Clicking an empty area (or a label) takes the focus out of the text box, so its placeholder shows again.</summary>
    sealed class ClickToUnfocus : IMessageFilter
    {
        static bool installed;
        public static void Install()
        {
            if (installed) return;
            installed = true;
            Application.AddMessageFilter(new ClickToUnfocus());
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x0201 /* WM_LBUTTONDOWN */) return false;
            var c = Control.FromHandle(m.HWnd);
            if (c is null or TextBoxBase or ButtonBase or ListView || c.FindForm() is not { } form) return false;
            if (c is Field) return false;   // its border focuses the text box
            Control focused = form.ActiveControl;
            while (focused is ContainerControl { ActiveControl: { } inner }) focused = inner;
            if (focused is TextBoxBase) form.ActiveControl = null;
            return false;
        }
    }

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        var d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    public static void SetTheme(IntPtr hwnd, string name) { try { SetWindowTheme(hwnd, name, null); } catch { } }

    /// <summary>Barra de titulo oscura (Windows 10 20H1+ / 11).</summary>
    public static void DarkTitleBar(Form f)
    {
        var on = 1;
        try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { }
        var caption = 0x00180E0E; // COLORREF (BGR) del fondo
        try { DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); } catch { }
    }

    /// <summary>Barras de desplazamiento oscuras.</summary>
    public static void DarkScrollbars(Control c)
    {
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
        else c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
    }

    public static ToolStripRenderer MenuRenderer { get; } = new ToolStripProfessionalRenderer(new DarkMenuColors()) { RoundedEdges = false };

    sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Card;
        public override Color ImageMarginGradientBegin => Card;
        public override Color ImageMarginGradientMiddle => Card;
        public override Color ImageMarginGradientEnd => Card;
        public override Color MenuBorder => CardBorder;
        public override Color MenuItemBorder => Selection;
        public override Color MenuItemSelected => Selection;
        public override Color SeparatorDark => CardBorder;
        public override Color SeparatorLight => CardBorder;
    }
}

/// <summary>Control with sizes of its own to recalculate when the scale changes.</summary>
interface IScaled { void Rescaled(); }

/// <summary>Tarjeta con esquinas redondeadas y titulo.</summary>
class Card : Panel
{
    readonly Label title;
    string text;
    bool collapsible, collapsed;
    public event Action CollapsedChanged;
    public readonly Panel Body = new() { Dock = DockStyle.Fill, BackColor = Theme.Card };

    public Card(string text, bool fill = false)
    {
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Padding = new Padding(16, 12, 16, 14);
        Margin = new Padding(0, 0, 0, 12);
        Dock = fill ? DockStyle.Fill : DockStyle.Top;
        if (!fill) { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Body.AutoSize = true; Body.AutoSizeMode = AutoSizeMode.GrowAndShrink; Body.Dock = DockStyle.Top; }
        title = new Label { Text = text, Dock = DockStyle.Top, AutoSize = false, Height = 30, Font = Theme.Title, ForeColor = Theme.Gold, BackColor = Theme.Card };
        this.text = text;
        Controls.Add(Body);
        Controls.Add(title);
        title.Click += (_, _) => { if (collapsible) { Collapsed = !Collapsed; CollapsedChanged?.Invoke(); } };
    }

    protected void HideTitle() => Controls.Remove(title);

    public string Title { get => text; set { text = value; UpdateTitle(); } }

    /// <summary>Clicking the title folds the card down to its title.</summary>
    public bool Collapsible { get => collapsible; set { collapsible = value; title.Cursor = value ? Cursors.Hand : Cursors.Default; UpdateTitle(); } }
    public bool Collapsed { get => collapsed; set { collapsed = value; Body.Visible = !value; UpdateTitle(); } }
    void UpdateTitle() => title.Text = collapsible ? (collapsed ? "▸  " : "▾  ") + text : text;

    public Color TitleColor { get => title.ForeColor; set => title.ForeColor = value; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Bg);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(r, Theme.Px(this, 10));
        using var b = new SolidBrush(Theme.Card);
        using var p = new Pen(Theme.CardBorder);
        e.Graphics.FillPath(b, path);
        e.Graphics.DrawPath(p, path);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

/// <summary>Boton plano redondeado. Primary = dorado.</summary>
sealed class FlatBtn : Button
{
    bool hover, down;
    public bool Primary { get; set; }

    public FlatBtn()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.Base;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12, 5, 12, 5);
        Margin = new Padding(0, 4, 8, 4);
        BackColor = Theme.Card;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = Primary ? (hover ? Theme.GoldHover : Theme.Gold) : (hover ? Theme.SecondaryHover : Theme.Secondary);
        if (down) fill = ControlPaint.Dark(fill, 0.05f);
        if (!Enabled) fill = Color.FromArgb(34, 38, 52);
        using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(this, 7)))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, path);
        var fg = !Enabled ? Theme.Muted : Primary ? Color.FromArgb(26, 20, 8) : Theme.Text;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues)
            using (var p = new Pen(Theme.Blue) { DashStyle = DashStyle.Dot })
            using (var path = Theme.Round(new Rectangle(2, 2, Width - 5, Height - 5), 6))
                g.DrawPath(p, path);
    }
}

/// <summary>Boton con una bandera dibujada (en = EE.UU., es = España) para cambiar el idioma.</summary>
sealed class FlagButton : Control
{
    readonly string code;
    bool hover;
    public bool Selected { get; set; }

    public FlagButton(string code)
    {
        this.code = code;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(38, 28);
        Margin = new Padding(4, 0, 0, 0);
        Cursor = Cursors.Hand;
        BackColor = Theme.Bg;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(4, 4, Width - 9, Height - 9);
        using var clip = Theme.Round(r, 4);
        var state = g.Save();
        g.SetClip(clip);
        g.SmoothingMode = SmoothingMode.None;
        if (code == "es")
        {
            using var red = new SolidBrush(Color.FromArgb(198, 11, 30));
            using var yellow = new SolidBrush(Color.FromArgb(255, 196, 0));
            g.FillRectangle(red, r);
            g.FillRectangle(yellow, r.X, r.Y + r.Height / 4f, r.Width, r.Height / 2f);
        }
        else
        {
            using var red = new SolidBrush(Color.FromArgb(178, 34, 52));
            using var blue = new SolidBrush(Color.FromArgb(60, 59, 110));
            g.FillRectangle(Brushes.White, r);
            var h = r.Height / 13f;
            for (var i = 0; i < 13; i += 2) g.FillRectangle(red, r.X, r.Y + i * h, r.Width, h);
            g.FillRectangle(blue, r.X, r.Y, r.Width * 0.42f, h * 7);
            using var star = new SolidBrush(Color.FromArgb(220, 255, 255, 255));
            for (var y = 0; y < 3; y++)
                for (var x = 0; x < 4; x++)
                    g.FillRectangle(star, r.X + 1.5f + x * (r.Width * 0.42f - 2) / 4f, r.Y + 1.5f + y * h * 2.2f, 1.2f, 1.2f);
        }
        g.Restore(state);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!Selected && !hover)
            using (var dim = new SolidBrush(Color.FromArgb(120, Theme.Bg)))
                g.FillPath(dim, clip);
        using var pen = new Pen(Selected ? Theme.Gold : hover ? Theme.Muted : Theme.CardBorder, Selected ? 2f : 1f);
        using var border = Theme.Round(Selected ? Rectangle.Inflate(r, 2, 2) : r, 5);
        g.DrawPath(pen, border);
    }
}

/// <summary>Campo de texto oscuro con borde redondeado.</summary>
sealed class Field : Panel, IScaled
{
    public readonly TextBox Box = new()
    {
        BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Text, Font = Theme.Base, AutoSize = false
    };

    readonly Label hint;

    public Field(string placeholder, bool password = false)
    {
        DoubleBuffered = true;
        BackColor = Theme.Card;
        Height = 34;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Margin = new Padding(0, 3, 0, 3);
        // A label of our own: the text box's hint gets lost when the whole window is painted at once, and Windows' is too dark.
        hint = new Label { Text = placeholder, AutoSize = false, AutoEllipsis = true, UseMnemonic = false, BackColor = Theme.Input, ForeColor = Color.FromArgb(122, 130, 152), Font = Theme.Base, Cursor = Cursors.IBeam, TextAlign = ContentAlignment.MiddleLeft, Padding = Padding.Empty };
        hint.MouseDown += (_, _) => Box.Focus();
        void ShowHint() => hint.Visible = Box.TextLength == 0 && !Box.Focused;
        Box.TextChanged += (_, _) => ShowHint();
        Box.GotFocus += (_, _) => ShowHint();
        Box.LostFocus += (_, _) => ShowHint();
        Controls.Add(hint);
        Box.UseSystemPasswordChar = password;
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Controls.Add(Box);
        Click += (_, _) => Box.Focus();
    }

    // Always the same height (scaled), whatever the container does.
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified) =>
        base.SetBoundsCore(x, y, width, Theme.Px(this, 34), specified);

    public override Size GetPreferredSize(Size proposed) => new(Width, Theme.Px(this, 34));

    // Moved to a monitor with another scale: the row must take the new height.
    // The row uses the last height that was asked for, which Windows may have scaled: ask again, with a real change.
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Rescaled(); }
    public void Rescaled()
    {
        var h = Theme.Px(this, 34);
        base.SetBoundsCore(Left, Top, Width, h + 1, BoundsSpecified.Height);
        base.SetBoundsCore(Left, Top, Width, h, BoundsSpecified.Height);
    }

    // The text box is a bit taller than the font: with the exact height Windows cuts the tail of g, p, y.
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int side = Theme.Px(this, 10), h = Math.Min(Height - 2, Box.Font.Height + Theme.Px(this, 4));
        Box.SetBounds(side, (Height - h) / 2, Math.Max(0, Width - side * 2), h);
        hint?.SetBounds(side, 2, Math.Max(0, Width - side * 2), Height - 4);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Card);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(this, 7));
        using var b = new SolidBrush(Theme.Input);
        using var p = new Pen(Box.Focused ? Theme.Blue : Theme.InputBorder);
        e.Graphics.FillPath(b, path);
        e.Graphics.DrawPath(p, path);
    }
}

/// <summary>ListView oscuro con encabezado y filas dibujados a mano.</summary>
sealed class DarkList : ListView, IScaled
{
    public DarkList()
    {
        OwnerDraw = true;
        View = View.Details;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Font = Theme.Base;
        DoubleBuffered = true;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        // Tema oscuro de Windows para la lista y su encabezado (sin lineas claras ni hueco blanco).
        HandleCreated += (_, _) =>
        {
            Theme.SetTheme(Handle, "DarkMode_Explorer");
            var header = Theme.SendMessage(Handle, 0x101F /* LVM_GETHEADER */, IntPtr.Zero, IntPtr.Zero);
            if (header != IntPtr.Zero) Theme.SetTheme(header, "DarkMode_ItemsView");
        };
        // Fila mas alta: un ImageList vacio de 30 px de alto (a la escala del monitor).
        HandleCreated += (_, _) => ScaleRows();
    }

    /// <summary>What the rows are sorted by: the column's number from 1, negative from Z to A, 0 for the list's own order.</summary>
    public int SortedBy { get => sortedBy; set { if (sortedBy == value) return; sortedBy = value; RedrawHeader(); } }
    int sortedBy;

    /// <summary>Clicking a column title sorts by it, again reverses it, and once more goes back to the list's own order.</summary>
    public void LetSort(Action<int> sort)
    {
        HeaderStyle = ColumnHeaderStyle.Clickable;
        ColumnClick += (_, e) => sort(sortedBy == e.Column + 1 ? -sortedBy : sortedBy == -(e.Column + 1) ? 0 : e.Column + 1);
    }

    void RedrawHeader()
    {
        if (IsHandleCreated && Theme.SendMessage(Handle, 0x101F /* LVM_GETHEADER */, IntPtr.Zero, IntPtr.Zero) is var header && header != IntPtr.Zero)
            InvalidateRect(header, IntPtr.Zero, true);
    }

    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    /// <summary>The order of Windows' own lists: ignores upper case, and 2 goes before 10.</summary>
    public static readonly IComparer<string> Natural = Comparer<string>.Create(StrCmpLogicalW);

    readonly List<int> widths = new();
    /// <summary>Adds a column; width in pixels at 100 %.</summary>
    public void AddColumn(string text, int width) { widths.Add(width); Columns.Add(text, width); }

    public void Rescaled() => ScaleRows();

    void ScaleRows()
    {
        FillLastColumn();
        var h = Math.Min(256, Theme.Px(this, 30));
        if (SmallImageList?.ImageSize.Height != h) SmallImageList = new ImageList { ImageSize = new Size(1, h) };
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); ScaleRows(); }

    // Windows cambia el tamano de Font al pasar a un monitor con otra escala: las variantes salen de ella.
    Font small, bold;
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        small = new Font(Theme.Small.FontFamily, Font.Size * 0.9f, Font.Unit);
        bold = new Font(Theme.Bold.FontFamily, Font.Size, Font.Unit);
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        using var b = new SolidBrush(Theme.Card);
        e.Graphics.FillRectangle(b, e.Bounds);
        using var p = new Pen(Theme.CardBorder);
        e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        var r = e.Bounds; r.Inflate(-Theme.Px(this, 6), 0);
        var sorted = Math.Abs(sortedBy) == e.ColumnIndex + 1;
        var text = !sorted ? e.Header.Text : ((sortedBy > 0 ? "▲ " : "▼ ") + e.Header.Text).TrimEnd();
        TextRenderer.DrawText(e.Graphics, text, small ?? Theme.Small, r, sorted ? Theme.Gold : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        var selected = e.Item.Selected;
        using (var b = new SolidBrush(selected ? Theme.Selection : Theme.Card))
            e.Graphics.FillRectangle(b, e.Bounds);
        var r = e.Bounds; r.Inflate(-Theme.Px(this, 6), 0);
        var color = e.ColumnIndex == 0 && e.SubItem.Text == "▶" ? Theme.Gold : e.Item.ForeColor;
        TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Equals(e.Item.Font, Theme.Bold) ? bold ?? Theme.Bold : Font, r, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | (e.ColumnIndex == 0 ? 0 : TextFormatFlags.EndEllipsis));
    }

    /// <summary>
    /// Las columnas llenan la lista: la ultima ocupa lo que sobra, y si no caben se achican todas en
    /// proporcion (menos la primera, la de la marca), asi nunca hace falta moverse hacia el lado.
    /// </summary>
    public void FillLastColumn()
    {
        if (Columns.Count < 2 || widths.Count != Columns.Count) return;
        var first = Theme.Px(this, widths[0]);
        var room = Math.Max(0, ClientSize.Width - first - 2);
        var shrink = Math.Min(1.0, room / (double)Math.Max(1, widths.Skip(1).Sum(w => Theme.Px(this, w))));
        var used = 0;
        for (var i = 0; i < Columns.Count; i++)
        {
            var w = i == 0 ? first : i == Columns.Count - 1 ? room - used : (int)(Theme.Px(this, widths[i]) * shrink);
            if (i > 0) used += w;
            if (Columns[i].Width != w) Columns[i].Width = w;
        }
    }

    // The columns always fit, so there is never a horizontal bar: Windows would flash one while resizing.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0083 /* WM_NCCALCSIZE */ && GetWindowLong(Handle, -16) is var style && (style & 0x00100000 /* WS_HSCROLL */) != 0)
            SetWindowLong(Handle, -16, style & ~0x00100000);
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    protected override void OnResize(EventArgs e) { base.OnResize(e); FillLastColumn(); }
}

/// <summary>Read-only list of lines with a colored mark; long lines wrap instead of being cut (mods panel).</summary>
sealed class WrapList : Panel, IScaled
{
    public readonly List<(string Mark, string Text, Color Color)> Items = new();
    int MarkWidth => Theme.Px(this, 26);
    int RowPad => Theme.Px(this, 4);
    int Side => Theme.Px(this, 6);
    const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left;

    public WrapList()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        BackColor = Theme.Card;
        Font = Theme.Base;
        HandleCreated += (_, _) => Theme.SetTheme(Handle, "DarkMode_Explorer");   // barra de desplazamiento oscura
    }

    int TextWidth => Math.Max(60, ClientSize.Width - MarkWidth - Side * 2);
    Size Measure(string text) => TextRenderer.MeasureText(text, Font, new Size(TextWidth, int.MaxValue), Flags);

    /// <summary>Call after changing Items.</summary>
    public void UpdateItems() { Relayout(); Invalidate(); }

    public void Rescaled() => UpdateItems();

    void Relayout()
    {
        var h = Items.Sum(i => Measure(i.Text).Height + RowPad * 2);
        AutoScrollMinSize = new Size(0, h);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Relayout(); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var y = AutoScrollPosition.Y;
        foreach (var (mark, text, color) in Items)
        {
            var size = Measure(text);
            TextRenderer.DrawText(e.Graphics, mark, Font, new Point(Side, y + RowPad), color, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(Side + MarkWidth, y + RowPad, TextWidth, size.Height), color, Flags);
            y += size.Height + RowPad * 2;
        }
    }
}

/// <summary>Check box drawn by hand: Windows paints the text of a disabled one almost black, unreadable on the dark theme.</summary>
sealed class DarkCheck : CheckBox
{
    bool hover;

    public DarkCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = true;
        Font = Theme.Base;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
    }

    int Box => Theme.Px(this, 17);
    int Gap => Theme.Px(this, 8);
    const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine;

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), Flags);
        return new Size(Box + Gap + t.Width + 4, Math.Max(Box, t.Height) + Theme.Px(this, 6));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(1, (Height - Box) / 2, Box - 1, Box - 1);
        using (var path = Theme.Round(box, Theme.Px(this, 4)))
        using (var fill = new SolidBrush(!Checked ? Theme.Input : Enabled ? Theme.Gold : Theme.Muted))
        using (var border = new Pen(Checked ? fill.Color : Focused || hover ? Theme.Blue : Theme.Muted))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
        if (Checked)
            using (var p = new Pen(Color.FromArgb(26, 20, 8), Box / 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[]
                {
                    new PointF(box.X + box.Width * 0.24f, box.Y + box.Height * 0.52f),
                    new PointF(box.X + box.Width * 0.43f, box.Y + box.Height * 0.71f),
                    new PointF(box.X + box.Width * 0.77f, box.Y + box.Height * 0.31f),
                });
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Box + Gap, 0, Width - Box - Gap, Height), Enabled ? ForeColor : Theme.Muted, Flags);
    }
}

/// <summary>Two sections with a divider to drag. Keeps the proportion when the window is resized; double-click resets it.</summary>
sealed class Split : SplitContainer, IScaled
{
    readonly double initial;
    readonly int min1, min2;
    double ratio;
    bool dragging, hover;
    int grab;
    public event Action RatioChanged;

    /// <param name="ratio">Share of the first section (0-1).</param>
    /// <param name="min1">Smallest size of each section, in pixels at 100 %.</param>
    public Split(Orientation orientation, double ratio, int min1, int min2)
    {
        Orientation = orientation;
        initial = this.ratio = ratio;
        this.min1 = min1; this.min2 = min2;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        TabStop = false;
        BackColor = Theme.Bg;
        Panel1MinSize = Panel2MinSize = 0;
        SplitterWidth = 12;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Cursor = Vertical ? Cursors.VSplit : Cursors.HSplit;
        Panel1.Cursor = Panel2.Cursor = Cursors.Default;
        new ToolTip().SetToolTip(this, Engine.T("Arrastra para cambiar el tamaño. Doble clic: tamaño original.", "Drag to resize. Double-click: original size."));
    }

    bool Vertical => Orientation == Orientation.Vertical;
    int Total => (Vertical ? Width : Height) - SplitterWidth;

    public double Ratio { get => ratio; set { ratio = Math.Clamp(value, 0, 1); Apply(); } }

    public void Rescaled() => Apply();

    void Apply()
    {
        var total = Total;
        if (total <= 0 || Panel2Collapsed) return;
        int a = Theme.Px(this, min1), b = Theme.Px(this, min2);
        if (a + b > total) { a = (int)(total * (double)a / (a + b)); b = total - a; }
        var d = Math.Clamp((int)Math.Round(total * ratio), a, total - b);
        if (d != SplitterDistance) SplitterDistance = d;
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Apply(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || Panel2Collapsed) return;
        dragging = true;
        grab = (Vertical ? e.X : e.Y) - SplitterDistance;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        hover = true;
        if (dragging && Total > 0)
        {
            // Nothing is drawn while the sections move; then everything at once.
            Theme.SendMessage(Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
            try { Ratio = ((Vertical ? e.X : e.Y) - grab) / (double)Total; }
            finally { Theme.SendMessage(Handle, 0x000B, 1, IntPtr.Zero); }
            Invalidate(true);
            (FindForm() ?? (Control)this).Update();   // as one frame of the whole window
            return;
        }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        Capture = false;
        if (Total > 0) ratio = SplitterDistance / (double)Total;   // lo que se ve, con los minimos aplicados
        Invalidate();
        RatioChanged?.Invoke();
    }

    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { dragging = false; Ratio = initial; RatioChanged?.Invoke(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Bg);
        if (Panel2Collapsed) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = SplitterRectangle;
        int len = Theme.Px(this, 44), thick = Math.Max(3, Theme.Px(this, 4));
        var grip = Vertical
            ? new Rectangle(r.X + (r.Width - thick) / 2, r.Y + (r.Height - len) / 2, thick, len)
            : new Rectangle(r.X + (r.Width - len) / 2, r.Y + (r.Height - thick) / 2, len, thick);
        using var b = new SolidBrush(dragging || hover ? Theme.Gold : Theme.InputBorder);
        using var path = Theme.Round(grip, Math.Max(1, thick / 2));
        e.Graphics.FillPath(b, path);
    }
}
