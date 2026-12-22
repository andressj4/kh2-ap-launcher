using System.Text;

namespace FastSeed;

/// <summary>Lines of the ClientSession log, in color. One shows what the launcher does and another what the KH2 Client says.</summary>
sealed class LogBox : Panel, IScaled
{
    static ClientSession Session => ClientSession.Current;
    readonly LineSource source;
    // Windows' text box keeps using the scale of the monitor it was created on, so it is created again on each change.
    sealed class TextArea : RichTextBox
    {
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); if (IsHandleCreated) BeginInvoke(RecreateHandle); }
    }

    readonly TextArea text = new()
    {
        ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Theme.Mono,
        ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, HideSelection = true, ShortcutsEnabled = true
    };
    bool stale = true;

    public LogBox(LineSource source)
    {
        this.source = source;
        Dock = DockStyle.Fill;
        BackColor = Theme.Card;
        Controls.Add(text);
        Theme.DarkScrollbars(text);
        text.HandleCreated += (_, _) => { stale = true; if (Visible) BeginInvoke(Render); };
        text.FontChanged += (_, _) => Render();
        VisibleChanged += (_, _) => { if (Visible && stale) Render(); };
        Session.LineAdded += OnLine;
        Disposed += (_, _) => Session.LineAdded -= OnLine;
    }

    public void Rescaled()
    {
        stale = true;   // drawn again now, or when its page is shown
        if (IsHandleCreated && Visible) BeginInvoke(Render);
    }

    bool Shows(LogEntry e) => (e.Source & source) != 0;

    readonly List<LogEntry> pending = new();

    // A connection brings dozens of lines at once: they are drawn together.
    void OnLine(LogEntry e)
    {
        if (!Visible || !text.IsHandleCreated || stale) { stale = true; return; }
        pending.Add(e);
        if (pending.Count == 1) BeginInvoke(Flush);
    }

    void Flush()
    {
        var lines = pending.Where(Shows).ToList();
        pending.Clear();
        if (stale || lines.Count == 0) return;
        if (text.GetLineFromCharIndex(text.TextLength) > 9000) { Render(); return; }
        Append(lines);
    }

    /// <summary>Writes everything again.</summary>
    void Render()
    {
        if (!text.IsHandleCreated || IsDisposed) return;
        stale = false;
        pending.Clear();
        Theme.SendMessage(text.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
        try { text.Clear(); Append(Session.Lines.Where(Shows).ToList()); }
        finally { Theme.SendMessage(text.Handle, 0x000B, 1, IntPtr.Zero); }
        text.Invalidate();
    }

    void Append(List<LogEntry> lines)
    {
        if (lines.Count == 0) return;
        var follow = AtEnd();   // reading something above: don't jump
        int start = text.SelectionStart, length = text.SelectionLength;
        text.Select(text.TextLength, 0);
        text.SelectedRtf = ToRtf(lines);
        if (follow)
        {
            text.Select(text.TextLength, 0);
            Theme.SendMessage(text.Handle, 0x0115 /* WM_VSCROLL */, 7 /* SB_BOTTOM */, IntPtr.Zero);
        }
        else text.Select(start, length);
    }

    bool AtEnd()
    {
        if (text.TextLength == 0) return true;
        if (text.SelectionLength > 0) return false;
        var last = text.GetPositionFromCharIndex(text.TextLength);
        return last.Y < text.ClientSize.Height + text.Font.Height;
    }

    string ToRtf(List<LogEntry> lines)
    {
        var colors = new List<Color>();
        var body = new StringBuilder();
        foreach (var line in lines)
        {
            foreach (var (part, color) in line.Parts)
            {
                var c = colors.IndexOf(color);
                if (c < 0) { c = colors.Count; colors.Add(color); }
                body.Append("\\cf").Append(c + 1).Append(' ');
                foreach (var ch in part)
                    if (ch == '\n') body.Append("\\line ");
                    else if (ch is '\\' or '{' or '}') body.Append('\\').Append(ch);
                    else if (ch == '\t') body.Append("\\tab ");
                    else if (ch >= ' ' && ch < 127) body.Append(ch);
                    else if (ch > 127) body.Append("\\u").Append((short)ch).Append('?');
            }
            body.Append("\\par\n");
        }
        var table = string.Concat(colors.Select(c => $"\\red{c.R}\\green{c.G}\\blue{c.B};"));
        return $"{{\\rtf1\\ansi\\deff0{{\\fonttbl{{\\f0 {text.Font.Name};}}}}{{\\colortbl;{table}}}\\f0\\fs{Math.Round(text.Font.SizeInPoints * 2)} {body}}}";
    }
}

/// <summary>Name of a tab, underlined when it is the open one.</summary>
sealed class TabBtn : Control
{
    bool hover, selected;
    Color? dot;
    /// <summary>A colored dot before the name: how things are going in there.</summary>
    public Color? Dot { get => dot; set { if (dot == value) return; dot = value; Size = GetPreferredSize(Size.Empty); Invalidate(); } }
    int DotRoom => dot == null ? 0 : Theme.Px(this, 15);
    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    public TabBtn(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = text;
        Font = Theme.Title;
        AutoSize = true;
        Margin = new Padding(0, 0, 14, 0);
        Cursor = Cursors.Hand;
        BackColor = Theme.Bg;
    }

    public override Size GetPreferredSize(Size proposed) =>
        TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding) + new Size(Theme.Px(this, 4) + DotRoom, Theme.Px(this, 9));

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Parent?.PerformLayout(this, "Text"); Size = GetPreferredSize(Size.Empty); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Size = GetPreferredSize(Size.Empty); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(DotRoom, 0, Width - DotRoom, Height - Theme.Px(this, 4)), selected ? Theme.Gold : hover ? Theme.Text : Theme.Muted,
            TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        if (dot is { } color)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var d = new SolidBrush(color);
            var size = Theme.Px(this, 8);
            e.Graphics.FillEllipse(d, 1, (Height - Theme.Px(this, 4) - size) / 2 + 1, size, size);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        }
        if (!selected) return;
        using var b = new SolidBrush(Theme.Gold);
        var h = Math.Max(2, Theme.Px(this, 2));
        e.Graphics.FillRectangle(b, 0, Height - h - 1, Width, h);
    }
}

/// <summary>A window that redraws itself whole while it is resized, with a minimum size that works across monitors.</summary>
class SmoothForm : Form
{
    /// <summary>Smallest size, in pixels at 100 %.</summary>
    protected Size Smallest = new(400, 300);
    bool scaling;

    // Tamano minimo al arrastrar el borde (ver Theme.Prepare: MinimumSize da problemas entre monitores).
    protected override void WndProc(ref Message m)
    {
        // A un monitor con otra escala: Windows cambia cada control y despues lo hace Theme.Rescale. Nada se dibuja hasta entonces.
        if (m.Msg == 0x02E0 /* WM_DPICHANGED */ && Controls.Count > 0 && Controls[0].IsHandleCreated)
        {
            var inside = Controls[0];
            scaling = true;
            Theme.SendMessage(inside.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            try { base.WndProc(ref m); }
            finally { scaling = false; Theme.SendMessage(inside.Handle, 0x000B, 1, IntPtr.Zero); inside.Invalidate(true); }
            return;
        }
        // Al cambiar de tamano: sin dibujar mientras todo se acomoda, y despues entera de una vez.
        // Solo si el tamano cambia: pausar el dibujo descarta lo que estaba por dibujarse (y este aviso llega tambien al abrir un dialogo).
        if (!scaling && m.Msg == 0x0047 /* WM_WINDOWPOSCHANGED */ && (System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 32) & 1 /* SWP_NOSIZE */) == 0 && Visible && Controls.Count > 0 && Controls[0].IsHandleCreated)
        {
            var before = ClientSize;
            var root = Controls[0];
            Theme.SendMessage(root.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
            try { base.WndProc(ref m); }
            finally { Theme.SendMessage(root.Handle, 0x000B, 1, IntPtr.Zero); }
            root.Invalidate(true);
            if (ClientSize != before) Update();
            return;
        }
        base.WndProc(ref m);
        if (m.Msg != 0x0214 /* WM_SIZING */) return;
        var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Edges>(m.LParam);
        var area = Screen.FromControl(this).WorkingArea;
        int w = Math.Min(Theme.Px(this, Smallest.Width), area.Width - 20), h = Math.Min(Theme.Px(this, Smallest.Height), area.Height - 20), edge = (int)m.WParam;
        if (r.Right - r.Left < w) { if (edge is 1 or 4 or 7) r.Left = r.Right - w; else r.Right = r.Left + w; }
        if (r.Bottom - r.Top < h) { if (edge is 3 or 4 or 5) r.Top = r.Bottom - h; else r.Bottom = r.Top + h; }
        System.Runtime.InteropServices.Marshal.StructureToPtr(r, m.LParam, false);
        m.Result = 1;
    }

    // Windows junta el dibujo de todos los controles y lo muestra de una vez: sin parpadeo ni restos al arrastrar.
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x02000000 /* WS_EX_COMPOSITED */; return p; }
    }

    struct Edges { public int Left, Top, Right, Bottom; }
}
