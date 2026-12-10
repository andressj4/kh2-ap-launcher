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

    public static readonly Font Base = new("Segoe UI", 10f);
    public static readonly Font Bold = new("Segoe UI Semibold", 10f);
    public static readonly Font Title = new("Segoe UI Semibold", 11f);
    public static readonly Font Big = new("Segoe UI Semibold", 13f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Mono = new("Cascadia Mono", 9f);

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

/// <summary>Tarjeta con esquinas redondeadas y titulo.</summary>
sealed class Card : Panel
{
    readonly Label title;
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
        Controls.Add(Body);
        Controls.Add(title);
    }

    public string Title { get => title.Text; set => title.Text = value; }
    public Color TitleColor { get => title.ForeColor; set => title.ForeColor = value; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Bg);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(r, 10);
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
        using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 7))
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
sealed class Field : Panel
{
    public readonly TextBox Box = new()
    {
        BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Text, Font = Theme.Base, Dock = DockStyle.Fill
    };

    public Field(string placeholder, bool password = false)
    {
        DoubleBuffered = true;
        BackColor = Theme.Card;
        Padding = new Padding(10, 7, 10, 5);
        Height = 34;
        Dock = DockStyle.Fill;
        Margin = new Padding(0, 3, 0, 3);
        Box.PlaceholderText = placeholder;
        Box.UseSystemPasswordChar = password;
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Controls.Add(Box);
        Click += (_, _) => Box.Focus();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Card);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 7);
        using var b = new SolidBrush(Theme.Input);
        using var p = new Pen(Box.Focused ? Theme.Blue : Theme.InputBorder);
        e.Graphics.FillPath(b, path);
        e.Graphics.DrawPath(p, path);
    }
}

/// <summary>ListView oscuro con encabezado y filas dibujados a mano.</summary>
sealed class DarkList : ListView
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
        // Fila mas alta: un ImageList vacio de 30 px de alto.
        SmallImageList = new ImageList { ImageSize = new Size(1, 30) };
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        using var b = new SolidBrush(Theme.Card);
        e.Graphics.FillRectangle(b, e.Bounds);
        using var p = new Pen(Theme.CardBorder);
        e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        var r = e.Bounds; r.Inflate(-6, 0);
        TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, r, Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        var selected = e.Item.Selected;
        using (var b = new SolidBrush(selected ? Theme.Selection : Theme.Card))
            e.Graphics.FillRectangle(b, e.Bounds);
        var r = e.Bounds; r.Inflate(-6, 0);
        var color = e.ColumnIndex == 0 && e.SubItem.Text == "▶" ? Theme.Gold : e.Item.ForeColor;
        TextRenderer.DrawText(e.Graphics, e.SubItem.Text, e.Item.Font ?? Font, r, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    /// <summary>La ultima columna ocupa el ancho que sobra (asi no queda un hueco claro en el encabezado).</summary>
    public void FillLastColumn()
    {
        if (Columns.Count == 0) return;
        var used = 0;
        for (var i = 0; i < Columns.Count - 1; i++) used += Columns[i].Width;
        Columns[^1].Width = Math.Max(60, ClientSize.Width - used - 2);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); FillLastColumn(); }
}

/// <summary>Read-only list of lines with a colored mark; long lines wrap instead of being cut (mods panel).</summary>
sealed class WrapList : Panel
{
    public readonly List<(string Mark, string Text, Color Color)> Items = new();
    const int MarkWidth = 26, RowPad = 4, Side = 6;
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

    void Relayout()
    {
        var h = Items.Sum(i => Measure(i.Text).Height + RowPad * 2);
        AutoScrollMinSize = new Size(0, h);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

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