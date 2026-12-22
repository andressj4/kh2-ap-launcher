namespace FastSeed;

/// <summary>
/// Primera configuracion: deja OpenKH listo para KH2 sin el OpenKH Mods Manager
/// (componentes de OpenKH, Panacea, LuaBackend, datos del juego, mods de Archipelago y Build).
/// </summary>
sealed class SetupForm : Form
{
    static string T(string es, string en) => Engine.T(es, en);

    readonly string[] args;
    readonly Field fGame = new(T("Carpeta de KINGDOM HEARTS HD 1.5+2.5 ReMIX", "KINGDOM HEARTS HD 1.5+2.5 ReMIX folder"));
    readonly Field fRoot = new("");
    readonly Label lblGame = Note(), lblSpace = Note(), lblNow = Note();
    readonly DarkCheck cbEnablers = Check(T("KH2 Archipelago Enablers: DeathLink y autoguardado (usa el espacio de guardado 99)",
                                           "KH2 Archipelago Enablers: DeathLink and autosave (uses save slot 99)"));
    readonly DarkCheck cbQol = Check(T("Archipelago Companion QOL: minijuegos más rápidos y saltos", "Archipelago Companion QOL: faster minigames and skips"));
    readonly TextBox log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
        BackColor = Theme.Input, ForeColor = Theme.Muted, Font = Theme.Mono
    };
    readonly Bar bar = new() { Dock = DockStyle.Top, Height = 8, Margin = new Padding(0, 6, 0, 4) };
    readonly FlatBtn btnStart = new() { Text = T("Empezar", "Start setup"), Primary = true, Font = Theme.Bold };
    readonly FlatBtn btnExisting = new() { Text = T("Ya tengo OpenKH…", "I already have OpenKH…") };
    readonly FlatBtn btnCancel = new() { Text = T("Cancelar", "Cancel") };
    readonly FlatBtn browseGame = new() { Text = T("Elegir…", "Browse…"), Margin = new Padding(8, 0, 0, 0) };
    readonly FlatBtn browseRoot = new() { Text = T("Elegir…", "Browse…"), Margin = new Padding(8, 0, 0, 0) };
    readonly List<(string Key, Label Label)> steps = new();
    CancellationTokenSource cts;
    bool running, finished;

    public SetupForm(string[] args)
    {
        this.args = args;
        Text = T("KH2 Archipelago · Primera configuración", "KH2 Archipelago · First-time setup");
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
        StartPosition = FormStartPosition.CenterScreen; Size = new Size(820, 940); MinimumSize = new Size(700, 700);
        Padding = new Padding(18);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);

        var page = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, BackColor = Theme.Bg };
        Theme.DarkScrollbars(log);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.Controls.Add(new Label
        {
            AutoSize = true, Font = Theme.Big, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 4),
            Text = T("Vamos a dejar KH2 listo para Archipelago", "Let's get KH2 ready for Archipelago")
        });
        page.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(760, 0), ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 10),
            Text = T($"Se instala lo necesario de OpenKH {OpenKhSetup.OpenKhVersion} (no hace falta el OpenKH Mods Manager): Panacea y LuaBackend en la carpeta del juego, " +
                     "los datos del juego y los mods de Archipelago. Abre KH2 una vez y ciérralo antes de empezar.",
                     $"This installs what's needed from OpenKH {OpenKhSetup.OpenKhVersion} (no OpenKH Mods Manager needed): Panacea and LuaBackend in the game folder, " +
                     "the game data and the Archipelago mods. Launch KH2 once and close it before starting.")
        });

        // ---- juego
        var game = new Card(T("Juego", "Game")) { Margin = new Padding(0, 0, 0, 10) };
        browseGame.Click += (_, _) => { if (PickFolder(fGame.Box.Text) is { } d) { fGame.Box.Text = d; CheckGame(); } };
        fGame.Width = 560;
        fGame.Box.Leave += (_, _) => CheckGame();
        Stack(game, Row(fGame, browseGame), lblGame);
        page.Controls.Add(game);

        // ---- carpeta de OpenKH
        var dest = new Card(T("Carpeta de instalación", "Install folder")) { Margin = new Padding(0, 0, 0, 10) };
        browseRoot.Click += (_, _) => { if (PickFolder(fRoot.Box.Text) is { } d) { fRoot.Box.Text = Path.Combine(d, "OpenKH"); CheckSpace(); } };
        fRoot.Width = 560;
        fRoot.Box.Text = Path.Combine(Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'), "OpenKH");
        fRoot.Box.Leave += (_, _) => CheckSpace();
        Stack(dest, Row(fRoot, browseRoot), lblSpace);
        page.Controls.Add(dest);

        // ---- mods
        var mods = new Card(T("Mods de Archipelago", "Archipelago mods")) { Margin = new Padding(0, 0, 0, 10) };
        Stack(mods, new Label
        {
            AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 4),
            Text = T("Se instalan GoA ROM Edition y Archipelago Companion (obligatorios). Opcionales:",
                     "GoA ROM Edition and Archipelago Companion (required) are installed. Optional:")
        }, cbEnablers, cbQol);
        page.Controls.Add(mods);

        // ---- progreso
        var prog = new Card(T("Progreso", "Progress"), fill: true) { Margin = new Padding(0), MinimumSize = new Size(0, 280) };
        var stepList = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Top, BackColor = Theme.Card };
        foreach (var (key, text) in new[]
                 {
                     ("download", T("Preparando componentes de OpenKH", "Preparing OpenKH components")),
                     ("panacea", T("Instalando Panacea", "Installing Panacea")),
                     ("luabackend", T("Instalando LuaBackend", "Installing LuaBackend")),
                     ("extract", T("Extrayendo datos de KH2 (5-30 min)", "Extracting KH2 game data (5-30 min)")),
                     ("mods", T("Instalando mods de Archipelago", "Installing Archipelago mods")),
                     ("build", T("Build de los mods", "Building mods")),
                 })
        {
            var l = new Label { AutoSize = true, ForeColor = Theme.Muted, Text = "○  " + text, Tag = text, Margin = new Padding(0, 1, 0, 1) };
            steps.Add((key, l));
            stepList.Controls.Add(l);
        }
        var logHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Input, Padding = new Padding(6), Margin = new Padding(0, 6, 0, 0) };
        logHost.Controls.Add(log);
        prog.Body.Controls.Add(logHost);
        prog.Body.Controls.Add(lblNow);
        prog.Body.Controls.Add(bar);
        prog.Body.Controls.Add(stepList);
        lblNow.Dock = DockStyle.Top;
        page.RowStyles.Clear();
        for (var i = 0; i < 5; i++) page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(prog);

        // ---- botones
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(btnStart);
        buttons.Controls.Add(btnCancel);
        buttons.Controls.Add(btnExisting);
        btnExisting.Margin = new Padding(0, 4, 220, 4);
        btnStart.Click += async (_, _) => { if (finished) { DialogResult = DialogResult.OK; Close(); } else await Start(); };
        btnCancel.Click += (_, _) => { if (running) cts?.Cancel(); else Close(); };
        btnExisting.Click += (_, _) => UseExisting();

        // En una pantalla baja la pagina no cabe: se desplaza.
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
        Theme.DarkScrollbars(scroll);
        scroll.Controls.Add(page);
        void FitPage()
        {
            var h = Math.Max(scroll.ClientSize.Height, page.GetPreferredSize(new Size(scroll.ClientSize.Width, 0)).Height);
            if (page.Height != h) page.Height = h;
        }
        scroll.SizeChanged += (_, _) => FitPage();
        scroll.ClientSizeChanged += (_, _) => FitPage();
        Shown += (_, _) => FitPage();
        Controls.Add(scroll);
        Controls.Add(buttons);
        Theme.Prepare(this);

        FormClosing += (_, e) =>
        {
            if (!running) return;
            if (DarkMsg.Show(this, T("¿Cancelar la configuración? Puedes retomarla después: lo ya hecho no se repite.",
                                        "Cancel the setup? You can resume it later: finished steps aren't redone."),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) cts?.Cancel();
            e.Cancel = true;
        };
        Shown += (_, _) => { DetectGame(); CheckSpace(); };
    }

    // ------------------------------------------------------------------ comprobaciones

    void DetectGame()
    {
        var found = OpenKhSetup.DetectGames();
        if (found.Count > 0) fGame.Box.Text = found[0].Dir;
        CheckGame(found.Count > 0 ? T($"✔ Encontrado en {Store(found[0].Store)}.", $"✔ Found in {Store(found[0].Store)}.") : null);
    }

    static string Store(string s) => s == "EGS" ? "Epic Games" : "Steam";

    OpenKhSetup.Game CheckGame(string message = null)
    {
        try
        {
            var g = OpenKhSetup.GameFromFolder(fGame.Box.Text.Trim());
            lblGame.ForeColor = Theme.Ok;
            lblGame.Text = message ?? T($"✔ KH 1.5+2.5 ({Store(g.Store)}).", $"✔ KH 1.5+2.5 ({Store(g.Store)}).");
            return g;
        }
        catch (UserError e)
        {
            lblGame.ForeColor = fGame.Box.Text.Length == 0 ? Theme.Warn : Theme.Err;
            lblGame.Text = fGame.Box.Text.Length == 0
                ? T("No lo encontré en Steam ni en Epic: elige la carpeta del juego.", "Couldn't find it in Steam or Epic: pick the game folder.")
                : e.Message;
            return null;
        }
    }

    void CheckSpace()
    {
        var root = fRoot.Box.Text.Trim();
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!);
            var free = drive.AvailableFreeSpace >> 30;
            var need = (OpenKhSetup.DataBytes >> 30) + 2;
            var oneDrive = root.Contains("OneDrive", StringComparison.OrdinalIgnoreCase);
            lblSpace.ForeColor = free < need || oneDrive ? Theme.Err : Theme.Muted;
            lblSpace.Text = (oneDrive ? T("⚠ No uses una carpeta de OneDrive.  ", "⚠ Don't use a OneDrive folder.  ") : "") +
                            T($"Hacen falta unos {need} GB (datos del juego) más lo que ocupen tus mods. Libre en {drive.Name}: {free} GB.",
                              $"About {need} GB is needed (game data) plus whatever your mods take. Free on {drive.Name}: {free} GB.");
        }
        catch { lblSpace.ForeColor = Theme.Err; lblSpace.Text = T("Carpeta no válida.", "Invalid folder."); }
    }

    // ------------------------------------------------------------------ ejecutar

    async Task Start()
    {
        var game = CheckGame();
        if (game == null) { fGame.Box.Focus(); return; }
        var root = fRoot.Box.Text.Trim();
        if (root.Length == 0) return;
        root = Path.GetFullPath(root);
        var repos = new List<string> { "KH2FM-Mods-Num/GoA-ROM-Edition", "JaredWeakStrike/APCompanion" };
        if (cbEnablers.Checked) repos.Add("TopazTK/KH2-ArchipelagoEnablers");
        if (cbQol.Checked) repos.Add("JaredWeakStrike/AP_QOL");

        running = true;
        cts = new CancellationTokenSource();
        SetEditable(false);
        btnCancel.Text = T("Cancelar", "Cancel");
        Engine.Log = AppendLog;
        var ct = cts.Token;
        try
        {
            await Task.Run(() =>
            {
                var plan = new OpenKhSetup.Plan { Root = root, Game = game };
                OpenKhSetup.Run(plan, (label, f) => Ui(() => Progress(label, f)), ct);
                Ui(() => MarkDone("extract"));

                // OpenKH listo: el resto es lo mismo que en la ventana principal.
                Engine.SaveOpenKhFolder(root);
                Engine.Init(args);
                Ui(() => Progress(StepText("mods"), 0));
                for (var i = 0; i < repos.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    try { Engine.InstallAndEnable(repos[i]); }
                    catch (UserError e) when (i >= 2)   // un opcional que falla no detiene todo
                    {
                        AppendLog("⚠ " + e.Message);
                    }
                    var done = i + 1;
                    Ui(() => Progress(StepText("mods"), done / (double)repos.Count));
                }
                ct.ThrowIfCancellationRequested();
                Ui(() => Progress(StepText("build"), 0));
                Engine.BuildMods((n, total, mod) => Ui(() => Progress(StepText("build"), n / (double)total, mod)));
            }, ct);
            foreach (var (key, _) in steps) MarkDone(key);
            bar.Value = 1;
            lblNow.ForeColor = Theme.Ok;
            lblNow.Text = T("✔ Todo listo. Abre el launcher, instala tu seed y juega.", "✔ All set. Open the launcher, install your seed and play.");
            finished = true;
            btnStart.Text = T("Abrir el launcher", "Open the launcher");
            btnStart.Enabled = true;
            btnCancel.Visible = false;
        }
        catch (OperationCanceledException)
        {
            Failed(T("Cancelado. Vuelve a pulsar Empezar para seguir donde quedó.", "Cancelled. Press Start again to continue where it left off."));
        }
        catch (UserError e) { Failed(e.Message); }
        catch (Exception e) { AppendLog("ERROR: " + e); Failed(e.Message); }
        finally { running = false; }
    }

    // Los campos quedan de solo lectura (desactivados, Windows los dibuja casi ilegibles sobre el fondo oscuro).
    void SetEditable(bool on)
    {
        foreach (Control c in new Control[] { browseGame, browseRoot, cbEnablers, cbQol, btnStart, btnExisting }) c.Enabled = on;
        foreach (var f in new[] { fGame, fRoot })
        {
            f.Box.ReadOnly = !on;
            f.Box.ForeColor = on ? Theme.Text : Theme.Muted;
        }
    }

    void Failed(string message)
    {
        foreach (var (_, l) in steps.Where(s => s.Label.Text.StartsWith("◐")))
        {
            l.Text = "✖  " + l.Tag;
            l.ForeColor = Theme.Err;
        }
        lblNow.ForeColor = Theme.Err;
        lblNow.Text = message;
        AppendLog("⚠ " + message);
        SetEditable(true);
        btnStart.Text = T("Reintentar", "Retry");
    }

    string StepText(string key) => (string)steps.First(s => s.Key == key).Label.Tag;

    void Progress(string label, double f, string detail = null)
    {
        var i = steps.FindIndex(s => (string)s.Label.Tag == label);
        if (i < 0) return;
        for (var j = 0; j < i; j++) MarkDone(steps[j].Key);
        var l = steps[i].Label;
        l.Text = "◐  " + label;
        l.ForeColor = Theme.Gold;
        bar.Value = f;
        lblNow.ForeColor = Theme.Text;
        lblNow.Text = $"{label} — {f:P0}" + (detail != null ? $"  ·  {detail}" : "");
    }

    void MarkDone(string key)
    {
        var l = steps.First(s => s.Key == key).Label;
        if (l.Text.StartsWith("✔")) return;
        l.Text = "✔  " + l.Tag;
        l.ForeColor = Theme.Ok;
    }

    void AppendLog(string s) => Ui(() => log.AppendText(s.Replace("\n", Environment.NewLine) + Environment.NewLine));

    void Ui(Action a)
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(a); else a();
    }

    // Quien ya tiene OpenKH (con su asistente hecho) lo elige y listo.
    void UseExisting()
    {
        using var dlg = new OpenFileDialog
        {
            Title = T("¿Dónde está OpenKh.Tools.ModsManager.exe?", "Where is OpenKh.Tools.ModsManager.exe?"),
            Filter = "OpenKh.Tools.ModsManager.exe|OpenKh.Tools.ModsManager.exe"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        Engine.SaveOpenKhFolder(Path.GetDirectoryName(dlg.FileName));
        DialogResult = DialogResult.OK;
        Close();
    }

    // ------------------------------------------------------------------ piezas

    string PickFolder(string start)
    {
        using var dlg = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = Text };
        if (Directory.Exists(start)) dlg.InitialDirectory = start;
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
    }

    static Label Note() => new() { AutoSize = true, MaximumSize = new Size(740, 0), ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 4, 0, 0) };

    static DarkCheck Check(string text) => new() { Text = text, BackColor = Theme.Card, Margin = new Padding(0, 2, 0, 2) };

    static void Stack(Card card, params Control[] controls)
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Top, BackColor = Theme.Card };
        f.Controls.AddRange(controls);
        card.Body.Controls.Add(f);
    }

    static FlowLayoutPanel Row(params Control[] controls)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card, Margin = Padding.Empty };
        f.Controls.AddRange(controls);
        return f;
    }

    /// <summary>Barra de progreso plana (dorada sobre gris).</summary>
    sealed class Bar : Control
    {
        double value;
        public double Value { get => value; set { this.value = Math.Clamp(value, 0, 1); Invalidate(); } }
        public Bar() { DoubleBuffered = true; BackColor = Theme.Secondary; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Secondary);
            using var b = new SolidBrush(Theme.Gold);
            e.Graphics.FillRectangle(b, 0, 0, (int)(Width * value), Height);
        }
    }
}
