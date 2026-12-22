namespace FastSeed;

/// <summary>
/// The KH2 Client: its connection, what it says, writing to it, and hints. It takes the whole window, in the
/// launcher's second tab or detached in a window of its own; both show the same ClientSession.
/// </summary>
sealed class ClientPage : Panel
{
    static string T(string es, string en) => Engine.T(es, en);
    static ClientSession Session => ClientSession.Current;

    readonly Label status = new() { AutoSize = true, AutoEllipsis = true, Anchor = AnchorStyles.Left, Font = Theme.Title, ForeColor = Theme.Text, BackColor = Theme.Card, Margin = new Padding(0, 0, 0, 2), UseMnemonic = false };
    readonly Label game = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted, BackColor = Theme.Card, Margin = new Padding(0, 0, 0, 0) };
    readonly FlatBtn connect = new() { Primary = true, Font = Theme.Bold };
    readonly DarkCheck auto = new() { BackColor = Theme.Card, Text = Engine.T("Conectar solo", "Connect automatically"), Margin = new Padding(8, 9, 14, 0) };
    readonly Field server = new(T("host:puerto", "host:port")) { Width = 250, Anchor = AnchorStyles.Left, Margin = new Padding(0, 5, 8, 0) };
    readonly DarkList hints = new() { Dock = DockStyle.Fill, TabStop = false };
    readonly DarkList matches = new() { Dock = DockStyle.Fill, TabStop = false, Visible = false };
    readonly Card hintsCard = new("Hints", fill: true) { Margin = Padding.Empty };
    readonly Field hintBox = new(T("Ítem (dónde está) o lugar (qué tiene)", "Item (where it is) or location (what it has)"));
    readonly Field sayBox = new(T("Mensaje o comando: !hint, !missing, /help…", "Message or command: !hint, !missing, /help…"));
    readonly Label points = new() { AutoSize = true, Dock = DockStyle.Bottom, ForeColor = Theme.Muted, BackColor = Theme.Card, Font = Theme.Small, Padding = new Padding(0, 6, 0, 0) };
    readonly List<string> history = new();
    int historyAt;

    public readonly Split Split = new(Orientation.Vertical, 0.47, 360, 400);
    public TextBox Server => server.Box;
    public bool Auto { get => auto.Checked; set => auto.Checked = value; }
    public event Action ConnectClicked, AutoClicked, HintSortClicked;
    /// <summary>Detach, or put back in the launcher.</summary>
    public event Action DetachClicked;

    public ClientPage(bool detached)
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        Margin = Padding.Empty;

        // ---- connection
        var top = new PlainCard { Padding = new Padding(16, 10, 14, 10) };
        var row = Row(DockStyle.Top, new Control[] { Stack(status, game), server, connect, auto, null });
        var detach = new FlatBtn { Text = detached ? T("Volver a acoplar", "Dock back") : T("⧉  Desacoplar", "⧉  Detach"), Margin = new Padding(0, 4, 0, 4) };
        detach.Click += (_, _) => DetachClicked?.Invoke();
        new ToolTip().SetToolTip(detach, detached ? T("Pone el KH2 Client otra vez dentro del launcher.", "Puts the KH2 Client back inside the launcher.") : T("Abre el KH2 Client en una ventana aparte.", "Opens the KH2 Client in a window of its own."));
        row.Controls.Add(detach, 4, 0);
        connect.Click += (_, _) => ConnectClicked?.Invoke();
        auto.Click += (_, _) => AutoClicked?.Invoke();
        server.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ConnectClicked?.Invoke(); } };
        new ToolTip().SetToolTip(auto, T("Al instalar una seed y al pulsar Jugar. Si la sala cambia de puerto, busca el nuevo.",
                                         "When you install a seed and when you press Play. If the room changes port, it finds the new one."));
        top.Body.Controls.Add(row);

        // ---- what it says, and writing to it
        var send = new FlatBtn { Text = T("Enviar", "Send"), Margin = new Padding(8, 2, 0, 2) };
        send.Click += (_, _) => Send();
        var sayRow = Row(DockStyle.Bottom, sayBox, send);
        sayRow.Padding = new Padding(0, 8, 0, 0);
        sayBox.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Send(); e.SuppressKeyPress = true; }
            else if (e.KeyCode is Keys.Up or Keys.Down && history.Count > 0)
            {
                historyAt = Math.Clamp(historyAt + (e.KeyCode == Keys.Up ? -1 : 1), 0, history.Count);
                sayBox.Box.Text = historyAt < history.Count ? history[historyAt] : "";
                sayBox.Box.SelectionStart = sayBox.Box.TextLength;
                e.SuppressKeyPress = true;
            }
        };
        var talk = new Card("KH2 Client", fill: true) { Margin = Padding.Empty };
        talk.Body.Controls.Add(new LogBox(LineSource.Client));
        talk.Body.Controls.Add(sayRow);

        // ---- hints
        var ask = new FlatBtn { Text = T("Pedir hint", "Get hint"), Primary = true, Font = Theme.Bold, Margin = new Padding(8, 2, 0, 2) };
        ask.Click += (_, _) => AskHint();
        var hintRow = Row(DockStyle.Top, hintBox, ask);
        hintRow.Padding = new Padding(0, 0, 0, 6);
        hintBox.Box.TextChanged += (_, _) => FillMatches();
        hintBox.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { AskHint(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { hintBox.Box.Text = ""; e.SuppressKeyPress = true; }
            else if (e.KeyCode is Keys.Up or Keys.Down && matches.Visible && matches.Items.Count > 0)
            {
                var at = matches.SelectedIndices.Count > 0 ? matches.SelectedIndices[0] + (e.KeyCode == Keys.Up ? -1 : 1) : 0;
                var item = matches.Items[Math.Clamp(at, 0, matches.Items.Count - 1)];
                item.Selected = true;
                item.EnsureVisible();
                e.SuppressKeyPress = true;
            }
        };

        hints.AddColumn("", 28);
        hints.AddColumn(T("Ítem", "Item"), 150);
        hints.AddColumn(T("Lugar", "Location"), 290);
        hints.AddColumn(T("Para", "For"), 95);
        hints.AddColumn(T("Mundo", "World"), 95);
        hints.AddColumn(T("Estado", "Status"), 80);
        hints.LetSort(by => { Session.HintSort = by; HintSortClicked?.Invoke(); });
        matches.AddColumn("", 8);
        matches.AddColumn(T("Tipo", "Type"), 90);
        matches.AddColumn(T("Clic para elegir", "Click to pick"), 500);
        matches.MouseClick += (_, e) => { if (matches.GetItemAt(e.X, e.Y) is { } it) Pick(it); };

        hintsCard.Body.Controls.Add(hints);
        hintsCard.Body.Controls.Add(matches);
        hintsCard.Body.Controls.Add(hintRow);
        hintsCard.Body.Controls.Add(points);

        Split.Panel1.Controls.Add(talk);
        Split.Panel2.Controls.Add(hintsCard);
        Controls.Add(Split);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.Bg });
        Controls.Add(top);

        Session.Changed += UpdateState;
        Session.HintsChanged += FillHints;
        Disposed += (_, _) => { Session.Changed -= UpdateState; Session.HintsChanged -= FillHints; };
        FillHints();
        UpdateState();
    }

    static Control Stack(params Control[] controls)
    {
        var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Card, Margin = Padding.Empty, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var c in controls) t.Controls.Add(c);
        return t;
    }

    // First control takes all the room; the rest, what they need.
    static TableLayoutPanel Row(DockStyle dock, params Control[] controls)
    {
        var t = new TableLayoutPanel { Dock = dock, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = controls.Length, RowCount = 1, BackColor = Theme.Card };
        for (var i = 0; i < controls.Length; i++)
        {
            t.ColumnStyles.Add(i == 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            if (controls[i] != null) t.Controls.Add(controls[i], i, 0);
        }
        return t;
    }

    // ------------------------------------------------------------- state

    public static (string Text, Color Color) Describe()
    {
        var s = Session;
        return s.State switch
        {
            ClientSession.Status.Starting => (T("Abriendo...", "Starting..."), Theme.Gold),
            ClientSession.Status.Searching => (T("Buscando el servidor...", "Looking for the server..."), Theme.Gold),
            ClientSession.Status.Connecting => (T("Conectando...", "Connecting..."), Theme.Gold),
            ClientSession.Status.Connected => (T($"Conectado como {s.Target?.Slot}", $"Connected as {s.Target?.Slot}"), Theme.Ok),
            ClientSession.Status.Waiting => (T("Esperando al servidor...", "Waiting for the server..."), Theme.Warn),
            ClientSession.Status.Failed => (s.Detail, Theme.Err),
            _ => (T("Sin conectar", "Not connected"), Theme.Muted)
        };
    }

    void UpdateState()
    {
        var s = Session;
        (status.Text, status.ForeColor) = Describe();
        (game.Text, game.ForeColor) = s.Joined
            ? ((s.GameOpen ? T("Enlazado con KH2", "Linked to KH2") : T("Esperando a que abras KH2", "Waiting for KH2 to open")) + (s.Total > 0 ? $"  ·  {s.Checked}/{s.Total} checks" : ""), s.GameOpen ? Theme.Ok : Theme.Muted)
            : (s.State == ClientSession.Status.Off ? T("Usa el KH2 Client de tu Archipelago, sin abrirlo aparte.", "Uses your Archipelago's KH2 Client, without opening it separately.") : s.State == ClientSession.Status.Waiting ? s.Detail : "", Theme.Muted);
        connect.Text = s.Active ? T("Desconectar", "Disconnect") : T("Conectar", "Connect");
        connect.Primary = !s.Active;
        connect.Invalidate();
        points.Text = !s.Joined || s.HintPoints == null ? T("Conéctate para ver y pedir hints.", "Connect to see and get hints.") :
            s.HintPrice is 0 ? T("Los hints son gratis en esta partida.", "Hints are free in this game.") :
            T($"Tienes {s.HintPoints} puntos  ·  cada hint cuesta {s.HintPrice}", $"You have {s.HintPoints} points  ·  each hint costs {s.HintPrice}");
        points.ForeColor = s.Joined && s.HintPoints >= s.HintPrice ? Theme.Ok : Theme.Muted;
    }

    // ------------------------------------------------------------- writing

    void Send()
    {
        var line = sayBox.Box.Text.Trim();
        if (line.Length == 0) return;
        if (history.LastOrDefault() != line) history.Add(line);
        historyAt = history.Count;
        sayBox.Box.Text = "";
        Session.Say(line);
    }

    // ------------------------------------------------------------- hints

    void FillHints()
    {
        hints.BeginUpdate();
        hints.Items.Clear();
        hints.SortedBy = Session.HintSort;
        foreach (var h in Sorted(Session.Hints, Session.HintSort))
        {
            var place = Place(h);
            var status = h.Found ? T("Encontrado", "Found") : h.Status switch
            {
                30 => T("Prioridad", "Priority"), 20 => T("Evitar", "Avoid"), 10 => T("Sin prioridad", "No priority"), _ => T("Pendiente", "Not found")
            };
            hints.Items.Add(new ListViewItem(new[] { h.Found ? "✔" : "", h.Item, place, h.Receiver, h.Finder, status })
            {
                ForeColor = h.Found ? Theme.Muted : h.Status == 30 ? Theme.Gold : Theme.Text, ToolTipText = $"{h.Item}\n{place}"
            });
        }
        hints.ShowItemToolTips = true;
        hints.EndUpdate();
        hints.FillLastColumn();
        var open = Session.Hints.Count(h => !h.Found);
        hintsCard.Title = open > 0 ? $"Hints ({open})" : "Hints";
    }

    static string Place(ApHint h) => h.Entrance.Length > 0 && h.Entrance != "Vanilla" ? $"{h.Location} ({h.Entrance})" : h.Location;

    /// <summary>Own order: what is left to find first, then priority, then mine. It also decides between equal rows of a sorted column.</summary>
    static IEnumerable<ApHint> Sorted(IEnumerable<ApHint> all, int by)
    {
        var own = all.OrderBy(h => h.Found).ThenByDescending(h => h.Status == 30).ThenByDescending(h => h.Mine);
        int Rank(ApHint h) => h.Found ? 3 : h.Status switch { 30 => 0, 20 => 2, _ => 1 };
        IEnumerable<ApHint> By<K>(Func<ApHint, K> key, IComparer<K> order = null) => by > 0 ? own.AsEnumerable().OrderBy(key, order) : own.AsEnumerable().OrderByDescending(key, order);
        return Math.Abs(by) switch
        {
            1 => By(h => h.Found),
            2 => By(h => h.Item, DarkList.Natural),
            3 => By(Place, DarkList.Natural),
            4 => By(h => h.Receiver, DarkList.Natural),
            5 => By(h => h.Finder, DarkList.Natural),
            6 => By(Rank),
            _ => own
        };
    }

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    bool IsName(string s) => Session.ItemNames.Any(n => Same(n, s)) || Session.LocationNames.Any(n => Same(n, s));

    void FillMatches()
    {
        var typed = hintBox.Box.Text.Trim();
        var show = typed.Length > 0 && !IsName(typed);
        if (show)
        {
            var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var found = Session.ItemNames.Select(n => (Kind: T("Ítem", "Item"), Name: n)).Concat(Session.LocationNames.Select(n => (Kind: T("Lugar", "Location"), Name: n)))
                .Where(x => words.All(w => x.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(x => x.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Take(60).ToList();
            matches.BeginUpdate();
            matches.Items.Clear();
            foreach (var (kind, name) in found) matches.Items.Add(new ListViewItem(new[] { "", kind, name }) { Tag = name });
            if (matches.Items.Count > 0) matches.Items[0].Selected = true;
            matches.EndUpdate();
            matches.FillLastColumn();
            show = found.Count > 0;
        }
        matches.Visible = show;
        hints.Visible = !show;
    }

    void Pick(ListViewItem it)
    {
        hintBox.Box.Text = (string)it.Tag;
        hintBox.Box.Focus();
        hintBox.Box.SelectionStart = hintBox.Box.TextLength;
    }

    // A hint costs points: with half a name, the first press only completes it.
    void AskHint()
    {
        var name = hintBox.Box.Text.Trim();
        if (name.Length == 0) { hintBox.Box.Focus(); return; }
        if (!IsName(name) && matches.Visible && matches.SelectedItems.Count > 0) { Pick(matches.SelectedItems[0]); return; }
        Session.Hint(name);
        if (Session.Joined) hintBox.Box.Text = "";
    }
}

/// <summary>A card without title, as tall as what it holds.</summary>
sealed class PlainCard : Card
{
    public PlainCard() : base("") { HideTitle(); Margin = Padding.Empty; }
}

/// <summary>The KH2 Client in a window of its own.</summary>
sealed class ClientWindow : SmoothForm
{
    public readonly ClientPage Page = new(detached: true);
    public event Action<int> ZoomKey;

    public ClientWindow()
    {
        Text = "KH2 Archipelago · KH2 Client";
        Font = Theme.Base;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Smallest = new Size(860, 420);
        Size = new Size(1240, 720);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
        var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14), BackColor = Theme.Bg };
        root.Controls.Add(Page);
        Controls.Add(root);
        KeyDown += (_, e) => { if (MainForm.ZoomStep(e) is var step and not 0) { e.SuppressKeyPress = true; ZoomKey?.Invoke(step); } };
        Theme.Prepare(this, live: true);
        Shown += (_, _) => ActiveControl = null;
    }
}
