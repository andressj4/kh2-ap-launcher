using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace FastSeed;

internal static class UiProgram
{
    public static ApplicationContext Context;

    [STAThread]
    static int Main()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (ApClient.IsHost(args, out var code)) return code;   // el KH2 Client corre en otro proceso de este mismo .exe
        ApplicationConfiguration.Initialize();
        // Init antes de crear la ventana: asi el idioma ya esta elegido al armar los controles.
        while (true)
        {
            try { Engine.Init(args); break; }
            catch (OpenKhNotFound)
            {
                // Primera vez: configuracion automatica, o elegir un OpenKH que ya este instalado.
                using var setup = new SetupForm(args);
                if (setup.ShowDialog() != DialogResult.OK) return 0;
            }
            catch (Exception e)
            {
                DarkMsg.Show(e.Message, "KH2 Archipelago", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
        Application.Run(Context = new ApplicationContext(new MainForm()));
        return 0;
    }
}

sealed class MainForm : SmoothForm
{
    static readonly HttpClient Http = CreateHttp();
    static string T(string es, string en) => Engine.T(es, en);

    readonly Field fRoom = new(T("archipelago.gg/room/...   o   ap-lobby.ionium.us/room/...", "archipelago.gg/room/...   or   ap-lobby.ionium.us/room/..."));
    readonly Field fSlot = new(T("Tu nombre de jugador", "Your player name"));
    readonly Field fServer = new(T("host:puerto     ej: archipelago.gg:38281", "host:port     e.g. archipelago.gg:38281"));
    TextBox txtRoom => fRoom.Box;
    TextBox txtSlot => fSlot.Box;
    TextBox txtServer => fServer.Box;

    readonly Label lblStatus = new() { AutoSize = true, Anchor = AnchorStyles.Left, Font = Theme.Title, ForeColor = Theme.Text, BackColor = Theme.Bg, Margin = Padding.Empty };
    readonly Label lblDot = new() { AutoSize = true, Text = "●", Anchor = AnchorStyles.Left, Font = Theme.Make("Segoe UI", 12f), ForeColor = Theme.Muted, BackColor = Theme.Bg, Margin = new Padding(0, 0, 4, 0) };
    readonly ClientPage client = new(detached: false) { Visible = false };
    readonly TabBtn tabSeeds = new("Seeds") { Selected = true };
    readonly TabBtn tabClient = new("KH2 Client");
    readonly Split splitLog = new(Orientation.Horizontal, 0.83, 320, 44);        // todo | registro
    readonly Split splitSides = new(Orientation.Vertical, 0.5, 400, 460);        // instalar/comprobar | listas
    readonly Split splitRight = new(Orientation.Horizontal, 0.56, 150, 100);     // mis seeds | mods
    readonly List<(string Key, Split Split)> splits = new();
    readonly List<(string Key, Card Card)> folds = new();
    readonly List<Button> busyButtons = new();
    readonly Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase);
    string settingsFile;

    public MainForm()
    {
        Text = "KH2 Archipelago · Seeds";
        Font = Theme.Base;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Smallest = new Size(1150, 780);
        Size = new Size(1440, 1000);   // Theme.Prepare la escala y la ajusta a la pantalla
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(18, 10, 18, 16), BackColor = Theme.Bg };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // ---- encabezado: estado (el nombre ya esta en la barra de titulo) + botones
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var tabs = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Margin = new Padding(0, 0, 0, 2) };
        tabSeeds.Font = tabClient.Font = Theme.Big;
        tabSeeds.Margin = tabClient.Margin = new Padding(0, 0, 22, 0);
        tabSeeds.Click += (_, _) => ShowPage(client: false);
        tabClient.Click += (_, _) => ShowPage(client: true);
        tabs.Controls.Add(tabSeeds);
        tabs.Controls.Add(tabClient);
        header.Controls.Add(tabs, 0, 0);
        header.SetColumnSpan(tabs, 2);
        lblStatus.Font = Theme.Base;
        header.Controls.Add(lblDot, 0, 1);
        header.Controls.Add(lblStatus, 1, 1);
        // ---- jugar (arriba a la derecha, siempre a la vista)
        var play = Btn(T("▶   Jugar KH2", "▶   Play KH2"), async () => await PlayGame(), busy: true, primary: true);
        play.Font = Theme.Big;
        play.Padding = new Padding(30, 9, 30, 9);
        play.Margin = new Padding(8, 6, 0, 0);
        play.BackColor = Theme.Bg;
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = Padding.Empty };
        // El boton del OpenKH Mods Manager solo aparece si esta instalado (la configuracion automatica no lo trae).
        foreach (var b in Engine.HasModsManager
                     ? new[] { Btn("OpenKH Mods Manager", () => Launch(Path.Combine(Engine.OpenKhRoot, "OpenKh.Tools.ModsManager.exe"))) }
                     : Array.Empty<Button>())
        {
            b.BackColor = Theme.Bg; b.Margin = new Padding(8, 12, 0, 0); tools.Controls.Add(b);
        }
        tools.Controls.Add(play);
        // Banderas para cambiar el idioma (reinicia la ventana con el idioma nuevo).
        var flags = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(16, 16, 0, 0) };
        foreach (var (code, tip) in new[] { ("en", "English"), ("es", "Español") })
        {
            var fb = new FlagButton(code) { Selected = (code == "en") == Engine.English };
            new ToolTip().SetToolTip(fb, tip);
            fb.Click += (_, _) => SwitchLanguage(code);
            flags.Controls.Add(fb);
        }
        tools.Controls.Add(flags);
        // Tamano del texto (y de toda la ventana), ademas de la escala de Windows.
        foreach (var (text, step) in new[] { ("A−", -1), ("A+", 1) })
        {
            var zb = Btn(text, () => ChangeZoom(step), busy: true);
            zb.BackColor = Theme.Bg;
            zb.Padding = new Padding(5, 3, 5, 3);
            zb.Margin = new Padding(step < 0 ? 14 : 4, 14, 0, 0);
            new ToolTip().SetToolTip(zb, step < 0 ? T("Texto más chico (Ctrl −)", "Smaller text (Ctrl −)") : T("Texto más grande (Ctrl +)", "Larger text (Ctrl +)"));
            tools.Controls.Add(zb);
        }
        new ToolTip().SetToolTip(play, T("Abre KH2 con tus mods (igual que Run Only) y conecta el KH2 Client.", "Starts KH2 with your mods (same as Run Only) and connects the KH2 Client."));
        header.Controls.Add(tools, 2, 0);
        header.SetRowSpan(tools, 2);
        root.Controls.Add(header, 0, 0);

        // ---- secciones: se agrandan y achican arrastrando la separacion entre ellas
        var pages = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = Padding.Empty };
        pages.Controls.Add(splitLog);
        pages.Controls.Add(client);
        root.Controls.Add(pages, 0, 1);
        splitLog.Panel1.Controls.Add(splitSides);
        splitSides.Panel2.Controls.Add(splitRight);
        var left = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Margin = Padding.Empty };
        Theme.DarkScrollbars(left);
        splitSides.Panel1.Controls.Add(left);

        var logCard = new Card(T("Registro", "Log"), fill: true) { Margin = Padding.Empty, Padding = new Padding(16, 8, 10, 10) };
        logCard.Body.Controls.Add(new LogBox(LineSource.Launcher));
        splitLog.Panel2.Controls.Add(logCard);

        BuildSavedSeeds(splitRight.Panel1);
        BuildModCheck(splitRight.Panel2);

        // ---- 1. instalar
        var cSeed = new Card(T("1 · Instalar una seed", "1 · Install a seed"));
        var tSeed = Grid();
        AddRow(tSeed, T("Nombre (slot)", "Name (slot)"), fSlot);
        AddRow(tSeed, T("Link de la sala", "Room link"), fRoom);
        AddRow(tSeed, "", Flow(
            Btn(T("Descargar e instalar", "Download and install"), async () => await DownloadAndInstall(), busy: true, primary: true),
            Btn(T("Instalar desde .zip…", "Install from .zip…"), async () => await InstallLocalZip(), busy: true)));
        AddRow(tSeed, "", Hint(T("Con el link de la sala (archipelago.gg o lobby de Ionium) baja tu seed por tu nombre. " +
                                 "Sin página web, usa el .zip de tu jugador o el AP_xxxx.zip completo (también puedes arrastrarlo a la ventana).",
                                 "With the room link (archipelago.gg or an Ionium lobby) it downloads your seed by name. " +
                                 "Without a web page, use your player's .zip or the full AP_xxxx.zip (you can also drag it onto the window).")));
        cSeed.Body.Controls.Add(tSeed);
        AddLeft(cSeed);

        // ---- 2. comprobar (opcional)
        var cCheck = new Card(T("2 · Comprobar seed (opcional)", "2 · Seed check (optional)"));
        var tCheck = Grid();
        AddRow(tCheck, T("Servidor", "Server"), fServer);
        AddRow(tCheck, "", Flow(
            Btn(T("Comprobar", "Check"), async () => await CheckServer(showOk: true), busy: true),
            Btn(T("Copiar servidor", "Copy server"), () => Copy(txtServer.Text, T("Servidor", "Server")))));
        AddRow(tCheck, "", Hint(T("Mira que la seed instalada sea la que corre en ese servidor (y que sea la de tu nombre). " +
                                  "Si hay servidor, se comprueba solo al instalar. Las salas web lo rellenan solas.",
                                  "Makes sure the installed seed is the one running on that server (and that it's yours). " +
                                  "If a server is set, it's checked automatically after installing. Web rooms fill it in for you.")));
        cCheck.Body.Controls.Add(tCheck);
        AddLeft(cCheck);

        // ---- pagina del cliente de Archipelago
        client.DetachClicked += () => DetachClient(true);
        WireClient(client);
        Session.AskRoom = RoomPort;
        Session.Changed += UpdateClient;
        Session.AddressFound += OnAddressFound;
        Session.PasswordNeeded += OnPasswordNeeded;

        splits.AddRange(new[] { ("split-log", splitLog), ("split-sides", splitSides), ("split-right", splitRight), ("split-client", client.Split) });
        folds.AddRange(new[] { ("fold-install", cSeed), ("fold-check", cCheck) });
        foreach (var (key, split) in splits)
            split.RatioChanged += () => { settings[key] = split.Ratio.ToString("0.###", CultureInfo.InvariantCulture); SaveSettings(); };
        foreach (var (key, card) in folds)
        {
            card.Collapsible = true;
            card.CollapsedChanged += () => { settings[key] = card.Collapsed ? "1" : "0"; SaveSettings(); };
        }

        // Arrastrar un .zip a la ventana lo instala.
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await InstallZip(files[0]);
        };


        void AddLeft(Control c)
        {
            if (left.Controls.Count > 0) Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.Bg });
            Add(c);
            void Add(Control x) { left.Controls.Add(x); x.BringToFront(); }
        }
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            var step = ZoomStep(e);
            if (step == 0) return;
            e.SuppressKeyPress = true;
            ChangeZoom(step);
        };
        Saves.AskIfNextOwns = n => Invoke(() => DarkMsg.Show(this,
            T($"Desde ahora cada seed tiene sus propias partidas guardadas. El juego ya tiene {n}.\n\n¿Son de la seed que estás instalando?\n\nSí: siguen en esta seed.\nNo: se guardan aparte y esta seed empieza vacía. Vuelven con \"Desactivar seed\".",
              $"From now on, each seed keeps its own save files. The game already has {n}.\n\nDo they belong to the seed you are installing?\n\nYes: they stay with this seed.\nNo: they are put aside and this seed starts empty. \"Disable seed\" brings them back."),
            T("Tus partidas guardadas", "Your save files"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
        Theme.Prepare(this, live: true);
        if (Engine.SavedSetting("maximized") == "1") WindowState = FormWindowState.Maximized;
        Load += (_, _) => OnLoaded();
        Shown += (_, _) => ActiveControl = null;
        DpiChanged += (_, _) => BeginInvoke(RefreshSeeds);
        FormClosing += (_, _) =>
        {
            if (!replaced) { SaveSettings(); Session.Disconnect(); }
            Session.Changed -= UpdateClient;
            Session.AddressFound -= OnAddressFound;
            Session.PasswordNeeded -= OnPasswordNeeded;
            if (clientWindow is { } w) { clientWindow = null; w.Close(); }
        };
    }

    public static int ZoomStep(KeyEventArgs e) => !e.Control || e.Alt ? 0
        : e.KeyCode is Keys.Oemplus or Keys.Add ? 1 : e.KeyCode is Keys.OemMinus or Keys.Subtract ? -1 : 0;

    // ------------------------------------------------------------ helpers UI

    static TableLayoutPanel Grid()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = Theme.Card };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ControlAdded += (_, e) =>
        {
            if (e.Control is Label { Tag: "hint" } l) Theme.FitWidth(l, t, () => t.ClientSize.Width - (int)t.ColumnStyles[0].Width - l.Margin.Horizontal);
        };
        return t;
    }

    static void AddRow(TableLayoutPanel t, string label, Control c)
    {
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted, BackColor = Theme.Card, Margin = new Padding(0, 0, 8, 0) }, 0, t.RowCount);
        t.Controls.Add(c, 1, t.RowCount++);
    }

    static Label Hint(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Theme.Muted, BackColor = Theme.Card, Font = Theme.Small,
        MaximumSize = new Size(520, 0), Margin = new Padding(0, 4, 0, 2), Tag = "hint"
    };

    static FlowLayoutPanel Flow(params Control[] controls)
    {
        var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = true, BackColor = Theme.Card, Margin = new Padding(0, 4, 0, 0) };
        f.Controls.AddRange(controls);
        return f;
    }

    Button Btn(string text, Action onClick, bool busy = false, bool primary = false)
    {
        var b = new FlatBtn { Text = text, Primary = primary };
        if (primary) b.Font = Theme.Bold;
        b.Click += (_, _) => onClick();
        if (busy) busyButtons.Add(b);
        return b;
    }

    Button Btn(string text, Func<Task> onClick, bool busy = false, bool primary = false) => Btn(text, () => { _ = onClick(); }, busy, primary);

    static void LogLine(string s) => Session.Log(s);

    bool busyNow;

    void SetBusy(bool busy)
    {
        busyNow = busy;
        foreach (var b in busyButtons) b.Enabled = !busy;
        UseWaitCursor = busy;
    }

    void RefreshStatus()
    {
        string text;
        try { text = Engine.StatusText(); }
        catch (Exception e) { text = e.Message; }
        lblStatus.Text = text;
        Engine.SeedInfo cur = null;
        try { cur = Engine.CurrentSeed(); } catch { }
        lblDot.ForeColor = cur != null ? Theme.Ok
                         : text.StartsWith(T("No hay build", "No build")) || text.StartsWith(T("OJO", "Careful")) ? Theme.Err
                         : Theme.Muted;
        RefreshSeeds();
    }

    // ------------------------------------------------------------ mis seeds

    readonly DarkList lvSeeds = new() { Dock = DockStyle.Fill };
    readonly Label lblEmpty = new()
    {
        AutoSize = true, ForeColor = Theme.Muted, BackColor = Theme.Card, Font = Theme.Base,
        Text = Engine.T("Vacía: instala una seed y aparecerá aquí.", "Empty: install a seed and it will show up here.")
    };

    void BuildSavedSeeds(Control parent)
    {
        var card = new Card(T("Mis seeds", "My seeds"), fill: true);
        lvSeeds.AddColumn("", 28);
        lvSeeds.AddColumn(T("Jugador", "Player"), 130);
        lvSeeds.AddColumn("Seed", 205);
        lvSeeds.AddColumn(T("Servidor", "Server"), 125);
        lvSeeds.AddColumn(T("Fecha", "Date"), 100);
        lvSeeds.DoubleClick += async (_, _) => { if (SelectedSeed() is { } s) await InstallSaved(s, play: false); };
        lvSeeds.KeyDown += async (_, e) =>
        {
            if (SelectedSeed() is not { } s) return;
            if (e.KeyCode == Keys.Delete) { e.Handled = true; await DeleteSaved(s); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; await InstallSaved(s, play: false); }
        };

        var menu = new ContextMenuStrip { Renderer = Theme.MenuRenderer, ForeColor = Theme.Text, Font = Theme.Base, BackColor = Theme.Card, ShowImageMargin = false };
        ToolStripMenuItem Item(string text, Action a)
        {
            var mi = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Padding = new Padding(4, 3, 4, 3) };
            mi.Click += (_, _) => a();
            return mi;
        }
        var miInstall = Item(T("Instalar esta seed", "Install this seed"), async () => { if (SelectedSeed() is { } s) await InstallSaved(s, play: false); });
        miInstall.Font = Theme.Bold;
        var miPlay = Item(T("Instalar y jugar", "Install and play"), async () => { if (SelectedSeed() is { } s) await InstallSaved(s, play: true); });
        var miServer = Item(T("Copiar servidor", "Copy server"), () => Copy(SelectedSeed()?.Info.Server, T("Servidor", "Server")));
        var miSlot = Item(T("Copiar nombre del jugador", "Copy player name"), () => Copy(SelectedSeed()?.Info.Slot, T("Nombre", "Name")));

        var miShow = Item(T("Mostrar en la carpeta", "Show in folder"), () => { if (SelectedSeed() is { } s) Process.Start("explorer.exe", $"/select,\"{s.Path}\""); });
        var miDisable = Item(T("Desactivar seed", "Disable seed"), async () => await DisableSeed());
        var miDelete = Item(T("Quitar de la lista (a la papelera)", "Remove from list (to Recycle Bin)"), async () => { if (SelectedSeed() is { } s) await DeleteSaved(s); });
        miDelete.ForeColor = Theme.Err;
        miDelete.ShortcutKeyDisplayString = T("Supr", "Del");
        menu.Items.AddRange(new ToolStripItem[] { miInstall, miPlay, new ToolStripSeparator(), miServer, miSlot, miShow, new ToolStripSeparator(), miDisable, miDelete });
        menu.Opening += (_, e) =>
        {
            var s = SelectedSeed();
            if (s == null) { e.Cancel = true; return; }
            menu.Font = Theme.Base;   // el tamaño del texto pudo cambiar
            miInstall.Font = Theme.Bold;
            miDisable.Visible = IsInstalled(s);
            miServer.Enabled = s.Info.Server != null;
            miSlot.Enabled = s.Info.Slot != null;
        };
        lvSeeds.ContextMenuStrip = menu;
        // Clic derecho selecciona la fila bajo el raton.
        lvSeeds.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && lvSeeds.GetItemAt(e.X, e.Y) is { } it) it.Selected = true;
        };

        var buttons = Flow(
            Btn(T("Instalar seleccionada", "Install selected"), async () => { if (SelectedSeed() is { } s) await InstallSaved(s, play: false); else LogLine(T("Elige una seed de la lista.", "Pick a seed from the list.")); }, busy: true, primary: true),
            Btn(T("Quitar seed", "Remove seed"), async () => await DeleteSaved(SelectedSeed() ?? InstalledSaved()), busy: true),
            Btn(T("Desactivar seed", "Disable seed"), async () => await DisableSeed(), busy: true),
            Btn(T("Abrir carpeta", "Open folder"), () => OpenPath(Engine.SeedsDir)));
        buttons.Dock = DockStyle.Bottom;
        var hint = Hint(T("Doble clic o Enter para cambiar a esa seed (2-3 s, sin Build). Clic derecho para más opciones.  ▶ = instalada",
                        "Double-click or Enter switches to that seed (2-3 s, no Build). Right-click for more options.  ▶ = installed"));
        hint.Dock = DockStyle.Bottom;
        Theme.FitWidth(hint, card.Body, () => card.Body.ClientSize.Width);
        hint.Padding = new Padding(0, 6, 0, 2);
        card.Body.Controls.Add(lvSeeds);
        card.Body.Controls.Add(hint);
        card.Body.Controls.Add(buttons);
        card.Margin = Padding.Empty;
        parent.Controls.Add(card);
    }

    Engine.SavedSeed SelectedSeed() => lvSeeds.SelectedItems.Count > 0 ? lvSeeds.SelectedItems[0].Tag as Engine.SavedSeed : null;

    void RefreshSeeds()
    {
        if (Engine.SeedsDir == null) return;
        List<Engine.SavedSeed> seeds;
        try { seeds = Engine.ListSavedSeeds(); }
        catch (Exception e) { LogLine(T("No pude leer la carpeta Seeds: ", "Couldn't read the Seeds folder: ") + e.Message); return; }
        var current = Engine.CurrentSeed()?.FileName;
        var selected = SelectedSeed()?.Path;
        lvSeeds.BeginUpdate();
        lvSeeds.Items.Clear();
        foreach (var s in seeds)
        {
            var installed = current != null && Path.GetFileName(s.Path).Equals(current, StringComparison.OrdinalIgnoreCase);
            var who = s.IsFull ? T("Zip de la sala", "Full room zip") + $" ({string.Join(", ", s.Slots)})" : s.Info.Slot ?? "?";
            var it = new ListViewItem(new[] { installed ? "▶" : "", who, s.Info.SeedName ?? "?", s.Info.Server ?? "—", s.Date.ToString("dd/MM HH:mm") })
            {
                Tag = s, ToolTipText = s.Path, ForeColor = s.IsFull ? Theme.Muted : Theme.Text
            };
            if (installed) { it.Font = Theme.Bold; it.ForeColor = Theme.Gold; }
            lvSeeds.Items.Add(it);
            if (s.Path == selected) it.Selected = true;
        }
        lvSeeds.ShowItemToolTips = true;
        // Lista vacia: un texto encima de la lista (en una fila quedaria cortado por la columna).
        if (lblEmpty.Parent == null)
        {
            lvSeeds.Controls.Add(lblEmpty);
        }
        lblEmpty.Font = lvSeeds.Font;
        lblEmpty.Location = new Point(Theme.Px(this, 34), Theme.Px(this, 44));
        lblEmpty.Visible = lvSeeds.Items.Count == 0;
        lvSeeds.EndUpdate();
        lvSeeds.FillLastColumn();
    }

    async Task InstallSaved(Engine.SavedSeed s, bool play, bool keepServer = false)
    {
        if (!s.IsFull && s.Info.Slot != null)
            txtSlot.Text = s.Info.Slot;
        else if (s.IsFull && txtSlot.Text.Trim().Length == 0 && s.Slots.Count > 1)
        {
            DarkMsg.Show(this, T("Es el zip de la sala con todos los jugadores; tiene varios de KH2 (", "This is the full room zip with every player; it has several KH2 players (") + string.Join(", ", s.Slots) +
                                  T(").\nEscribe tu nombre en \"Nombre (slot)\" y vuelve a intentarlo.", ").\nEnter your name in \"Name (slot)\" and try again."), T("¿Cuál jugador?", "Which player?"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // El ultimo puerto que funciono con esa seed, si lo hay: el del archivo suele estar viejo.
        if ((s.Info.SeedName != null ? settings.GetValueOrDefault("server-" + s.Info.SeedName) : null) is { } server || (server = s.Info.Server) != null)
            if (!keepServer) txtServer.Text = server;
        var before = Engine.CurrentSeed()?.FileName;
        if (before != null && before.Equals(Path.GetFileName(s.Path), StringComparison.OrdinalIgnoreCase) && !s.IsFull)
            LogLine(T("Esa seed ya está instalada.", "That seed is already installed."));
        else
            await InstallZip(s.Path);
        if (play && Engine.CurrentSeed() != null)
            await PlayGame();
    }

    static bool IsInstalled(Engine.SavedSeed s) =>
        Path.GetFileName(s.Path).Equals(Engine.CurrentSeed()?.FileName, StringComparison.OrdinalIgnoreCase);

    Engine.SavedSeed InstalledSaved() =>
        lvSeeds.Items.Cast<ListViewItem>().Select(i => i.Tag as Engine.SavedSeed).FirstOrDefault(s => s != null && IsInstalled(s));

    // Desactiva la seed instalada: el juego queda sin seed, pero la seed sigue en "Mis seeds".
    async Task DisableSeed()
    {
        if (Engine.CurrentSeed() == null) { LogLine(T("No hay ninguna seed instalada.", "No seed is installed.")); return; }
        LogLine("");
        StopClient();
        await Run(Engine.Remove);
    }

    // Quita la seed de "Mis seeds" (a la papelera). Si es la instalada, primero la desactiva.
    async Task DeleteSaved(Engine.SavedSeed s)
    {
        if (s == null) { LogLine(T("Elige una seed de la lista.", "Pick a seed from the list.")); return; }
        var installed = IsInstalled(s);
        var msg = T("¿Quitar esta seed de la lista? Se manda a la papelera.", "Remove this seed from the list? It goes to the Recycle Bin.") + $"\n\n{Path.GetFileName(s.Path)}" +
                  (installed ? T("\n\nEs la seed instalada: también se desactiva (el juego queda sin seed).", "\n\nIt's the installed seed: it gets disabled too (the game is left with no seed).") : "") +
                  T("\n\nSus partidas guardadas no se borran: vuelven si la instalas otra vez.", "\n\nIts save files are not deleted: they come back if you install it again.");
        if (DarkMsg.Show(this, msg, T("Quitar seed", "Remove seed"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (installed)
        {
            LogLine("");
            StopClient();
            if (!await Run(Engine.Remove)) return;
        }
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(s.Path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            LogLine(T("A la papelera: ", "Sent to Recycle Bin: ") + Path.GetFileName(s.Path));
        }
        catch (Exception e) { LogLine(T("No pude borrarla: ", "Couldn't delete it: ") + e.Message); }
        RefreshSeeds();
    }

    // --------------------------------------------------- revision de mods

    readonly WrapList lvMods = new() { Dock = DockStyle.Fill };
    Card cMods;
    DateTime modsListStamp;

    void BuildModCheck(Control parent)
    {
        cMods = new Card(T("Mods de Archipelago", "Archipelago mods"), fill: true) { Margin = new Padding(0) };
        btnBuild = (FlatBtn)Btn("Build", async () => await BuildNow(), busy: true);
        btnFixMods = (FlatBtn)Btn(T("Arreglar mods", "Fix mods"), FixMods, busy: true);
        btnInstallMods = (FlatBtn)Btn(T("Instalar mods AP…", "Install AP mods…"), async () => await InstallModsDialog(), busy: true);
        var btnAllMods = Btn(T("Mis mods…", "My mods…"), async () => await ModsDialog(), busy: true);
        var btnRecheck = Btn("⟳", () => RefreshMods(force: true));
        var buttons = Flow(btnBuild, btnFixMods, btnInstallMods, btnAllMods, btnRecheck);
        buttons.Dock = DockStyle.Bottom;
        new ToolTip().SetToolTip(btnBuild, T("Compila tus mods igual que \"Build Only\" del OpenKH Mods Manager y vuelve a aplicar tu seed.",
                                             "Builds your mods like the OpenKH Mods Manager's \"Build Only\" and re-applies your seed."));
        new ToolTip().SetToolTip(btnAllMods, T("Todos tus mods: activar, ordenar, quitar o instalar cualquiera de GitHub, Codeberg o un archivo.",
                                               "All your mods: enable, reorder, remove, or install any mod from GitHub, Codeberg or a file."));
        new ToolTip().SetToolTip(btnRecheck, T("Revisar de nuevo", "Check again"));
        new ToolTip().SetToolTip(btnFixMods, T("Ordena la lista (GoA ROM al final), activa los obligatorios, saca seeds y conflictos.",
                                               "Sorts the list (GoA ROM last), enables required mods, removes seeds and conflicts."));
        new ToolTip().SetToolTip(btnInstallMods, T("Descarga de GitHub o Codeberg los mods de Archipelago que falten (también los opcionales).",
                                                   "Downloads missing Archipelago mods from GitHub or Codeberg (optional ones too)."));
        cMods.Body.Controls.Add(lvMods);
        cMods.Body.Controls.Add(buttons);
        parent.Controls.Add(cMods);
        // Al volver a esta ventana (p. ej. desde el OpenKH Mods Manager) se revisa otra vez si cambio la lista de mods.
        Activated += (_, _) => { RefreshMods(force: false); RefreshSeeds(); };
    }

    List<Engine.SetupCheck> lastChecks = new();
    FlatBtn btnFixMods, btnInstallMods, btnBuild;

    // Despues de cambiar la lista hay que compilar los mods otra vez.
    async void AfterModListChange()
    {
        RefreshMods(force: true);
        if (DarkMsg.Show(this,
                T("Lista de mods actualizada.\n\nPara que el juego use los cambios hay que hacer el Build (unos minutos). ¿Hacerlo ahora?",
                  "Mod list updated.\n\nThe game only uses the changes after a Build (a few minutes). Build now?"),
                T("Falta el Build", "Build needed"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            await BuildNow(confirm: false);
    }

    async Task BuildNow(bool confirm = true)
    {
        var count = Engine.ListMods().Count(m => m.Enabled);
        if (confirm && DarkMsg.Show(this,
                T($"Se compilan tus {count} mods activados, igual que \"Build Only\" del OpenKH Mods Manager.\n" +
                  "Tarda unos minutos y reescribe la carpeta compilada de OpenKH. Tu seed se vuelve a aplicar sola al final.\n\n¿Continuar?",
                  $"Your {count} enabled mods will be built, same as the OpenKH Mods Manager's \"Build Only\".\n" +
                  "It takes a few minutes and rewrites OpenKH's compiled folder. Your seed is re-applied at the end.\n\nContinue?"),
                "Build", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (!EnsureManagerClosed()) return;
        LogLine("");
        var ok = await Run(() => Engine.BuildMods((n, total, mod) =>
            BeginInvoke(() => lblStatus.Text = T($"Build {n}/{total}: {mod}", $"Building {n}/{total}: {mod}"))));
        RefreshMods(force: true);
        if (ok) LogLine(T("✔ Build terminado. Ya puedes jugar.", "✔ Build finished. You're ready to play."));
    }

    bool EnsureManagerClosed()
    {
        while (Engine.ModsManagerRunning())
        {
            if (DarkMsg.Show(this, T("Cierra el OpenKH Mods Manager para poder cambiar su lista de mods y pulsa Reintentar.",
                                        "Close the OpenKH Mods Manager so its mod list can be changed, then press Retry."),
                    "OpenKH Mods Manager", MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry)
                return false;
        }
        return true;
    }

    void FixMods()
    {
        LogLine("");
        var (list, changes) = Engine.PlanModFixes();
        if (changes.Count == 0)
        {
            var missing = Engine.ApModStatus().Where(s => s.Mod.Required && s.Order == null).Select(s => s.Mod.Label).ToList();
            var msg = missing.Count > 0
                ? T("El orden está bien. Faltan mods: ", "The order is fine. Missing mods: ") + string.Join(", ", missing) + T(". Usa \"Instalar mods…\".", ". Use \"Install mods…\".")
                : T("No hay nada que arreglar en la lista de mods.", "Nothing to fix in the mod list.");
            LogLine(msg);
            DarkMsg.Show(this, msg, T("Arreglar mods", "Fix mods"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (DarkMsg.Show(this, T("Se harán estos cambios en tu lista de mods:\n\n", "These changes will be made to your mod list:\n\n") +
                                  string.Join("\n", changes.Select(c => "• " + c)) +
                                  T("\n\n(Se guarda una copia de la lista actual.) ¿Continuar?", "\n\n(A copy of the current list is saved.) Continue?"),
                T("Arreglar mods", "Fix mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (!EnsureManagerClosed()) return;
        try
        {
            Engine.SaveModList(list);
            foreach (var c in changes) LogLine("✔ " + c);
        }
        catch (Exception e) { LogLine("⚠ " + e.Message); DarkMsg.Show(this, e.Message, T("Atención", "Heads up"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        AfterModListChange();
    }

    async Task InstallModsDialog()
    {
        var status = Engine.ApModStatus().Where(s => s.Order is null or < 0).ToList();
        if (status.Count == 0)
        {
            LogLine(T("Todos los mods de Archipelago ya están instalados y activados.", "All Archipelago mods are already installed and enabled."));
            DarkMsg.Show(this, T("Todos los mods de Archipelago ya están instalados y activados.", "All Archipelago mods are already installed and enabled."),
                T("Instalar mods", "Install mods"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new Form
        {
            Text = T("Instalar mods de Archipelago", "Install Archipelago mods"), BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18), Icon = Icon
        };
        dlg.HandleCreated += (_, _) => Theme.DarkTitleBar(dlg);
        var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Dock = DockStyle.Fill };
        panel.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 10),
            Text = T("Se descargan de GitHub o Codeberg en tu carpeta de mods de OpenKH y se activan en el orden correcto.",
                     "They're downloaded from GitHub or Codeberg into your OpenKH mods folder and enabled in the right order.")
        });
        var boxes = new List<(DarkCheck Box, Engine.KnownMod Mod, bool Installed)>();
        foreach (var (mod, order) in status)
        {
            var state = order == null ? T("no instalado", "not installed") : T("instalado, desactivado", "installed, disabled");
            var kind = mod.Required ? T("obligatorio", "required") : T("opcional", "optional");
            var cb = new DarkCheck
            {
                BackColor = Theme.Bg, Checked = mod.Required, Margin = new Padding(0, 4, 0, 0),
                Text = $"{mod.Label}  ({kind}, {state})"
            };
            panel.Controls.Add(cb);
            panel.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(25, 0, 0, 4),
                Text = "github.com/" + mod.Repo + (mod.Why.Length > 0 ? "  —  " + mod.Why : "")
            });
            boxes.Add((cb, mod, order != null));
        }
        var ok = new FlatBtn { Text = T("Instalar / activar", "Install / enable"), Primary = true, Font = Theme.Bold, BackColor = Theme.Bg, DialogResult = DialogResult.OK };
        var cancel = new FlatBtn { Text = T("Cancelar", "Cancel"), BackColor = Theme.Bg, DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Bg, Margin = new Padding(0, 14, 0, 0) };
        row.Controls.Add(ok);
        row.Controls.Add(cancel);
        panel.Controls.Add(row);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        Theme.Prepare(dlg);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var chosen = boxes.Where(b => b.Box.Checked).ToList();
        if (chosen.Count == 0) return;
        if (!EnsureManagerClosed()) return;
        LogLine("");
        var done = await Run(() =>
        {
            foreach (var c in chosen.Where(c => !c.Installed))
                Engine.InstallMod(c.Mod.Repo);
            var (list, changes) = Engine.PlanModFixes(chosen.Select(c => c.Mod.Repo));
            Engine.SaveModList(list);
            foreach (var ch in changes) Engine.Log("✔ " + ch);
        });
        if (done) AfterModListChange();
        else RefreshMods(force: true);
    }

    // Ventana con todos los mods (como la lista del OpenKH Mods Manager): activar, ordenar, quitar e instalar.
    async Task ModsDialog()
    {
        if (!EnsureManagerClosed()) return;
        var original = Engine.ListMods().Where(m => m.Enabled).Select(m => m.Name).ToList();
        var dirty = false;

        using var dlg = new Form
        {
            Text = T("Mis mods", "My mods"), BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base,
            StartPosition = FormStartPosition.CenterParent, Size = new Size(900, 640), MinimumSize = new Size(700, 460),
            ShowInTaskbar = false, MinimizeBox = false, Padding = new Padding(16), Icon = Icon
        };
        dlg.HandleCreated += (_, _) => Theme.DarkTitleBar(dlg);

        var list = new DarkList { Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        list.AddColumn("", 36);
        list.AddColumn("#", 40);
        list.AddColumn(T("Mod", "Mod"), 300);
        list.AddColumn(T("Carpeta", "Folder"), 300);
        list.HandleCreated += (_, _) => Theme.DarkScrollbars(list);

        static bool On(ListViewItem i) => ((ModRow)i.Tag).On;
        static Engine.ModEntry M(ListViewItem i) => ((ModRow)i.Tag).Mod;
        ListViewItem Item(Engine.ModEntry m, bool enabled)
        {
            var it = new ListViewItem(new[] { "", "", m.Title, m.Name }) { Tag = new ModRow(m, enabled), ToolTipText = m.Description };
            return it;
        }
        void Renumber()
        {
            var n = 0;
            list.BeginUpdate();
            foreach (ListViewItem it in list.Items)
            {
                it.SubItems[0].Text = On(it) ? "☑" : "☐";
                it.SubItems[1].Text = On(it) ? (++n).ToString() : "";
                it.ForeColor = On(it) ? Theme.Text : Theme.Muted;
            }
            list.EndUpdate();
        }
        void Fill(string select = null)
        {
            list.Items.Clear();
            foreach (var m in Engine.ListMods()) list.Items.Add(Item(m, m.Enabled));
            Renumber();
            if (select != null)
                foreach (ListViewItem it in list.Items)
                    if (M(it).Name.Equals(select, StringComparison.OrdinalIgnoreCase)) { it.Selected = true; it.EnsureVisible(); }
        }
        List<string> Enabled() => list.Items.Cast<ListViewItem>().Where(On).Select(i => M(i).Name).ToList();
        ListViewItem Sel() => list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;

        void Toggle(ListViewItem it)
        {
            if (it == null) return;
            ((ModRow)it.Tag).On = !On(it);
            dirty = true;
            Renumber();
        }
        void Move(int delta)
        {
            var it = Sel();
            if (it == null) return;
            var i = it.Index + delta;
            if (i < 0 || i >= list.Items.Count) return;
            list.BeginUpdate();
            list.Items.Remove(it);
            list.Items.Insert(i, it);
            it.Selected = true;
            it.EnsureVisible();
            list.EndUpdate();
            dirty = true;
            Renumber();
        }
        list.MouseClick += (_, e) =>
        {
            var hit = list.HitTest(e.Location);
            if (hit.Item != null && hit.Item.SubItems.IndexOf(hit.SubItem) == 0) Toggle(hit.Item);
        };
        list.MouseDoubleClick += (_, e) => Toggle(list.HitTest(e.Location).Item);
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space) { Toggle(Sel()); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Up) { Move(-1); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Down) { Move(1); e.Handled = true; }
        };

        FlatBtn SideBtn(string text, Action a)
        {
            var b = new FlatBtn { Text = text, AutoSize = false, Size = new Size(170, 38), Margin = new Padding(0, 0, 0, 8) };
            b.Click += (_, _) => a();
            return b;
        }
        var side = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, WrapContents = false, Width = 190, Padding = new Padding(14, 0, 0, 0), BackColor = Theme.Bg };
        side.Controls.Add(SideBtn(T("▲  Subir", "▲  Move up"), () => Move(-1)));
        side.Controls.Add(SideBtn(T("▼  Bajar", "▼  Move down"), () => Move(1)));
        side.Controls.Add(SideBtn(T("Activar / desactivar", "Enable / disable"), () => Toggle(Sel())));
        side.Controls.Add(SideBtn(T("Abrir carpeta", "Open folder"), () =>
        {
            if (Sel() is { } s1 && M(s1) is var m) Launch(Path.Combine(Engine.ModsRoot, m.Name));
        }));
        side.Controls.Add(SideBtn(T("Desinstalar…", "Uninstall…"), () =>
        {
            if (Sel() is not { } it) return;
            var m = M(it);
            if (DarkMsg.Show(dlg, T($"¿Desinstalar {m.Title}?\n\nSu carpeta va a la papelera.", $"Uninstall {m.Title}?\n\nIts folder goes to the Recycle Bin."),
                    T("Desinstalar", "Uninstall"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(Path.Combine(Engine.ModsRoot, m.Name),
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                list.Items.Remove(it);
                dirty = true;
                Renumber();
                LogLine(T("Desinstalado: ", "Uninstalled: ") + m.Name);
            }
            catch (Exception e) { DarkMsg.Show(dlg, e.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }));
        side.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(170, 0), ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 10, 0, 0),
            Text = T("☑ = activado. Arriba = más prioridad.\nGoA ROM Edition va al final.\n\nEspacio activa/desactiva; Ctrl+↑/↓ mueve.",
                     "☑ = enabled. Top = highest priority.\nGoA ROM Edition goes last.\n\nSpace toggles; Ctrl+↑/↓ moves.")
        });

        // Instalar cualquier mod: autor/repo o link (lo mismo que acepta el + del OpenKH Mods Manager), o un archivo.
        var src = new Field(T("autor/repo  o  link de GitHub / Codeberg", "author/repo  or  GitHub / Codeberg link"));
        src.Width = 400;
        var install = new FlatBtn { Text = T("Instalar", "Install"), Primary = true, Font = Theme.Bold, Margin = new Padding(8, 0, 0, 0) };
        var fromFile = new FlatBtn { Text = T("Desde archivo…", "From file…"), Margin = new Padding(8, 0, 0, 0) };
        var lblInst = new Label { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(10, 9, 0, 0) };
        async Task DoInstall(string what, Func<bool, string> work)
        {
            install.Enabled = fromFile.Enabled = false;
            lblInst.Text = T("Instalando…", "Installing…");
            dlg.UseWaitCursor = true;
            try
            {
                string name;
                try { name = await Task.Run(() => work(false)); }
                catch (Engine.ModExists ex)
                {
                    if (DarkMsg.Show(dlg, ex.Message + T("\n\n¿Reemplazarlo?", "\n\nReplace it?"), T("Instalar mod", "Install mod"),
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { lblInst.Text = ""; return; }
                    name = await Task.Run(() => work(true));
                }
                // Nuevo mod: activado y arriba de la lista (como el OpenKH Mods Manager).
                var entry = Engine.ListMods().FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                            ?? new Engine.ModEntry(name, name, "", false);
                foreach (ListViewItem it in list.Items)
                    if (M(it).Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { list.Items.Remove(it); break; }
                var item = Item(entry, true);
                list.Items.Insert(0, item);
                item.Selected = true;
                item.EnsureVisible();
                dirty = true;
                Renumber();
                lblInst.Text = T($"✔ {entry.Title} instalado. Ordénalo y pulsa Guardar.", $"✔ {entry.Title} installed. Order it and press Save.");
                LogLine(T("Mod instalado: ", "Mod installed: ") + what);
            }
            catch (Exception e) { lblInst.Text = ""; DarkMsg.Show(dlg, e.Message, T("No se pudo instalar", "Couldn't install"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { install.Enabled = fromFile.Enabled = true; dlg.UseWaitCursor = false; }
        }
        install.Click += async (_, _) =>
        {
            var text = src.Box.Text.Trim();
            if (text.Length == 0) return;
            if (File.Exists(text)) { await DoInstall(text, ow => Engine.InstallModFromFile(text, ow)); src.Box.Text = ""; return; }
            (string repo, string url) parsed;
            try { parsed = Engine.ParseModSource(text); }
            catch (Exception e) { DarkMsg.Show(dlg, e.Message, T("Instalar mod", "Install mod"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            await DoInstall(parsed.repo, _ => { Engine.InstallMod(parsed.repo, parsed.url); return parsed.repo; });
            src.Box.Text = "";
        };
        async Task InstallFiles(IEnumerable<string> files)
        {
            foreach (var file in files) await DoInstall(Path.GetFileName(file), ow => Engine.InstallModFromFile(file, ow));
        }
        fromFile.Click += async (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = T("Instalar mod desde archivo", "Install mod from file"), Multiselect = true,
                Filter = T("Mods de OpenKH", "OpenKH mods") + " (*.zip;*.kh2pcpatch;*.lua)|*.zip;*.kh2pcpatch;*.lua"
            };
            if (ofd.ShowDialog(dlg) == DialogResult.OK) await InstallFiles(ofd.FileNames);
        };
        // Tambien se pueden arrastrar archivos a la ventana.
        dlg.AllowDrop = true;
        dlg.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        dlg.DragDrop += async (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) await InstallFiles(files); };
        src.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { install.PerformClick(); e.SuppressKeyPress = true; } };
        var installRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 12, 0, 0) };
        installRow.Controls.Add(new Label { AutoSize = true, Text = T("Instalar un mod:", "Install a mod:"), Margin = new Padding(0, 9, 8, 0) });
        installRow.Controls.Add(src);
        installRow.Controls.Add(install);
        installRow.Controls.Add(fromFile);
        installRow.Controls.Add(lblInst);

        var save = new FlatBtn { Text = T("Guardar", "Save"), Primary = true, Font = Theme.Bold };
        var cancel = new FlatBtn { Text = T("Cerrar", "Close"), DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, 12, 0, 0) };
        bottom.Controls.Add(cancel);
        bottom.Controls.Add(save);

        var hint = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(0, 0, 0, 10), MaximumSize = new Size(840, 0),
            Text = T("Tus mods instalados, como en el OpenKH Mods Manager. Puedes arrastrar aquí archivos .zip / .kh2pcpatch / .lua. Al guardar se escribe su lista; luego hace falta el Build.",
                     "Your installed mods, like in the OpenKH Mods Manager. You can drop .zip / .kh2pcpatch / .lua files here. Saving writes its mod list; a Build is needed afterwards.")
        };
        dlg.Controls.Add(list);
        dlg.Controls.Add(side);
        dlg.Controls.Add(installRow);
        dlg.Controls.Add(bottom);
        dlg.Controls.Add(hint);
        dlg.CancelButton = cancel;
        Theme.Prepare(dlg);
        dlg.Shown += (_, _) => { Fill(); list.FillLastColumn(); };
        dlg.FormClosing += (_, e) =>
        {
            if (dlg.DialogResult == DialogResult.OK || !dirty) return;
            var r = DarkMsg.Show(dlg, T("Tienes cambios sin guardar. ¿Guardarlos?", "You have unsaved changes. Save them?"),
                T("Mis mods", "My mods"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) e.Cancel = true;
            else if (r == DialogResult.Yes) dlg.DialogResult = DialogResult.OK;
        };

        dlg.ShowDialog(this);
        if (dlg.DialogResult != DialogResult.OK) { RefreshMods(force: true); return; }

        var enabled = Enabled();
        if (enabled.SequenceEqual(original, StringComparer.OrdinalIgnoreCase)) { RefreshMods(force: true); return; }
        if (!EnsureManagerClosed()) return;
        try { Engine.SaveModList(enabled); }
        catch (Exception e) { DarkMsg.Show(this, e.Message, T("Atención", "Heads up"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        await Task.CompletedTask;
        AfterModListChange();
    }

    sealed class ModRow { public Engine.ModEntry Mod; public bool On; public ModRow(Engine.ModEntry m, bool on) { Mod = m; On = on; } }

    void RefreshMods(bool force)
    {
        if (Engine.OpenKhRoot == null) return;
        var list = Path.Combine(Engine.OpenKhRoot, "mods-KH2.txt");
        var stamp = File.Exists(list) ? File.GetLastWriteTimeUtc(list) : DateTime.MinValue;
        if (!force && stamp == modsListStamp && lastChecks.Count > 0) return;
        modsListStamp = stamp;
        try { lastChecks = Engine.CheckSetup(); }
        catch (Exception e) { lastChecks = new() { new(Engine.CheckLevel.Error, T("No pude revisar: ", "Couldn't check: ") + e.Message) }; }

        lvMods.Items.Clear();
        foreach (var c in lastChecks.OrderBy(c => c.Level switch { Engine.CheckLevel.Error => 0, Engine.CheckLevel.Warn => 1, Engine.CheckLevel.Ok => 2, _ => 3 }))
        {
            var (mark, color) = c.Level switch
            {
                Engine.CheckLevel.Ok => ("✔", Theme.Ok),
                Engine.CheckLevel.Warn => ("⚠", Theme.Warn),
                Engine.CheckLevel.Info => ("–", Theme.Muted),
                _ => ("✖", Theme.Err)
            };
            lvMods.Items.Add((mark, c.Text, color));
        }
        lvMods.UpdateItems();
        var errors = lastChecks.Count(c => c.Level == Engine.CheckLevel.Error);
        var warns = lastChecks.Count(c => c.Level == Engine.CheckLevel.Warn);
        cMods.Title = T("Mods de Archipelago", "Archipelago mods") + "  ·  " +
                      (errors > 0 ? T($"{errors} problema(s)", $"{errors} problem(s)")
                     : warns > 0 ? T($"listo ({warns} aviso(s))", $"ready ({warns} warning(s))")
                     : T("todo bien", "all good"));
        cMods.TitleColor = errors > 0 ? Theme.Err : warns > 0 ? Theme.Warn : Theme.Ok;
        // Resaltar (dorado) el boton que resuelve lo que se ve en la lista.
        try
        {
            btnFixMods.Primary = Engine.PlanModFixes().Changes.Count > 0;
            btnInstallMods.Primary = Engine.ApModStatus().Any(s => s.Mod.Required && s.Order == null);
            btnBuild.Primary = !btnFixMods.Primary && !btnInstallMods.Primary && Engine.BuildOutdated();
            btnFixMods.Invalidate();
            btnInstallMods.Invalidate();
            btnBuild.Invalidate();
        }
        catch { /* solo es el color del boton */ }
    }

    async Task<bool> Run(Action work)
    {
        SetBusy(true);
        try
        {
            await Task.Run(work);
            return true;
        }
        catch (UserError e)
        {
            LogLine("");
            LogLine("⚠ " + e.Message);
            DarkMsg.Show(this, e.Message, T("Atención", "Heads up"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch (Exception e)
        {
            LogLine("ERROR: " + e);
            DarkMsg.Show(this, e.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally
        {
            SetBusy(false);
            RefreshStatus();
        }
    }

    void Copy(string text, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) { LogLine(T($"{what}: está vacío.", $"{what}: it's empty.")); return; }
        Clipboard.SetText(text);
        LogLine(T($"{what} copiado al portapapeles.", $"{what} copied to clipboard."));
    }

    void Launch(string exe, string args = "")
    {
        if (!File.Exists(exe)) { LogLine(T("No encuentro ", "Can't find ") + exe); return; }
        Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
    }

    static void OpenPath(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    // ------------------------------------------------------------- arranque

    void OnLoaded()
    {
        Engine.Log = LogLine;
        try
        {
            var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
            if (args.Length > 0 && !rebuilt) LogLine(T("Opciones: ", "Options: ") + string.Join(" ", args));
        }
        catch (Exception e)
        {
            DarkMsg.Show(this, e.Message, "FastSeed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        settingsFile = Path.Combine(Engine.StateDir, "ui-settings.txt");
        LoadSettings();
        if (int.TryParse(settings.GetValueOrDefault("hints-sort"), out var by) && Math.Abs((long)by) <= 6) Session.HintSort = by;
        foreach (var (key, split) in splits)
            if (double.TryParse(settings.GetValueOrDefault(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) split.Ratio = r;
        foreach (var (key, card) in folds)
            card.Collapsed = settings.GetValueOrDefault(key) == "1";
        txtRoom.Text = settings.GetValueOrDefault("room", "");
        txtSlot.Text = settings.GetValueOrDefault("slot", "");
        txtServer.Text = settings.GetValueOrDefault("server", "");
        RefreshStatus();
        RefreshMods(force: true);
        UpdateClient();
        if (settings.GetValueOrDefault("client-detached") == "1") DetachClient(true);
        else if (rebuilt && settings.GetValueOrDefault("page") == "client") ShowPage(client: true);
        if (!rebuilt) LogLine(T("Listo. Escribe tu nombre e instala la seed (link de la sala o .zip), o elige una de \"Mis seeds\".",
                  "Ready. Enter your name and install the seed (room link or .zip), or pick one from \"My seeds\"."));
    }

    void LoadSettings()
    {
        if (!File.Exists(settingsFile)) return;
        foreach (var line in File.ReadAllLines(settingsFile))
        {
            var i = line.IndexOf('=');
            if (i > 0) settings[line[..i]] = line[(i + 1)..];
        }
    }

    void SwitchLanguage(string code)
    {
        if (busyNow || (code == "en") == Engine.English) return;
        settings["lang"] = code;
        SaveSettings();
        Engine.English = code == "en";
        Rebuild();
    }

    bool rebuilt;   // reemplaza a otra ventana (ver Rebuild)
    bool replaced;

    // Idioma: arma la ventana de nuevo en el mismo lugar y la cambia por esta cuando ya
    // esta dibujada, sin cerrar el programa ni parpadear.
    void Rebuild()
    {
        var next = new MainForm { rebuilt = true, StartPosition = FormStartPosition.Manual };
        next.Location = WindowState == FormWindowState.Normal ? Location : RestoreBounds.Location;
        if (WindowState == FormWindowState.Maximized) next.Location = Screen.FromControl(this).WorkingArea.Location;
        Theme.Cloak(next, true);
        next.Show();
        if (WindowState == FormWindowState.Normal)
        {
            var area = Screen.FromControl(this).WorkingArea;
            next.Bounds = Bounds;   // si el minimo nuevo es mas grande, crece
            if (next.Size != Size) next.Bounds = Bounds;   // el primero pudo cambiarla de monitor (y de escala)
            next.Location = new Point(Math.Max(area.X, Math.Min(next.Left, area.Right - next.Width)), Math.Max(area.Y, Math.Min(next.Top, area.Bottom - next.Height)));
        }
        next.Refresh();
        Theme.Cloak(next, false);
        next.Activate();
        UiProgram.Context.MainForm = next;
        replaced = true;
        Close();
    }

    // Tamaño del texto (y de todo lo demás, en proporción).
    void ChangeZoom(int step)
    {
        if (busyNow) return;
        var i = Array.FindIndex(Theme.ZoomSteps, z => z >= Theme.Zoom - 0.001f);
        var next = Math.Clamp(i + step, 0, Theme.ZoomSteps.Length - 1);
        if (next == i) return;
        // Mas grande que esto, en esta pantalla las listas se quedarian sin espacio.
        if (step > 0 && 700 * DeviceDpi / 96f * Theme.ZoomSteps[next] > Screen.FromControl(this).WorkingArea.Height)
        {
            LogLine(T("Es el tamaño más grande que cabe en esta pantalla.", "That's the largest size that fits on this screen."));
            return;
        }
        settings["zoom"] = Math.Round(Theme.ZoomSteps[next] * 100).ToString(CultureInfo.InvariantCulture);
        SaveSettings();
        Theme.SetZoom(Theme.ZoomSteps[next]);
        RefreshSeeds();   // las filas en negrita usan la letra nueva
    }

    // La contraseña no se guarda en disco.
    void SaveSettings()
    {
        if (settingsFile == null) return;
        if (clientWindow != null) KeepClientBounds(clientWindow);
        settings["room"] = txtRoom.Text.Trim();
        settings["slot"] = txtSlot.Text.Trim();
        settings["server"] = txtServer.Text.Trim();
        if (WindowState != FormWindowState.Minimized) settings["maximized"] = WindowState == FormWindowState.Maximized ? "1" : "0";
        File.WriteAllLines(settingsFile, settings.Select(kv => kv.Key + "=" + kv.Value));
    }

    // --------------------------------------------------------- seed local

    async Task InstallLocalZip()
    {
        using var dlg = new OpenFileDialog
        {
            Title = T("Elige tu .zip de KH2 o el AP_xxxx.zip completo de la partida", "Pick your KH2 .zip or the game's full AP_xxxx.zip"),
            Filter = T("Seed de Archipelago (*.zip)|*.zip", "Archipelago seed (*.zip)|*.zip"),
            InitialDirectory = Engine.SeedsDir
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        await InstallZip(dlg.FileName);
    }

    async Task InstallZip(string file)
    {
        if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            LogLine(T("Eso no es un .zip: ", "That's not a .zip: ") + file);
            return;
        }
        var slot = txtSlot.Text.Trim();
        LogLine("");
        LogLine(T("Instalando ", "Installing ") + file);
        Engine.SeedInfo info = null;
        var wasOn = StopClient();
        var ok = await Run(() => info = Engine.Apply(file, slot));
        if (!ok) { if (wasOn) ConnectClient(manual: false); return; }
        if (info.Server != null && txtServer.Text.Trim().Length == 0)
            txtServer.Text = info.Server;
        await AfterInstall(info.Slot);
    }

    // Tras instalar: completa el nombre si estaba vacio y compara con el servidor si lo hay.
    async Task AfterInstall(string installedSlot)
    {
        if (txtSlot.Text.Trim().Length == 0 && installedSlot != null)
            txtSlot.Text = installedSlot;
        SaveSettings();
        if (AutoConnect && Archipelago != null)
            ConnectClient(manual: false);   // comprueba tambien que el servidor corra esta seed
        else if (txtServer.Text.Trim().Length > 0)
            await CheckServer(showOk: false);
        else
            LogLine(T("Opcional: pon el servidor en \"2 · Comprobar seed\" para confirmar que es la partida correcta.",
                      "Optional: enter the server in \"2 · Seed check\" to confirm it's the right game."));
    }

    // ------------------------------------------------- comprobar servidor

    bool autoPicking;

    /// <summary>
    /// Si la seed instalada no es la del servidor, busca en "Mis seeds" la que si corre ahi
    /// (por numero de seed y nombre del jugador) y la instala sola. true si la instalo.
    /// </summary>
    async Task<bool> PickSeedForServer(string server)
    {
        string serverSeed;
        try { serverSeed = await Engine.GetServerSeedName(server, CancellationToken.None); }
        catch { return false; }
        var slot = txtSlot.Text.Trim();
        var same = Engine.ListSavedSeeds().Where(s => s.Info.SeedName == serverSeed).ToList();
        if (same.Count == 0)
        {
            LogLine(T($"No tengo guardada la seed {serverSeed} en \"Mis seeds\": instálala con el link de la sala o el .zip.",
                      $"Seed {serverSeed} isn't in \"My seeds\": install it with the room link or the .zip."));
            return false;
        }
        var players = same.Where(s => !s.IsFull).ToList();
        Engine.SavedSeed pick =
            slot.Length > 0 ? players.FirstOrDefault(s => Engine.SameName(s.Info.Slot, slot))
                              ?? same.FirstOrDefault(s => s.IsFull && s.Slots.Any(x => Engine.SameName(x, slot)))
            : players.Count == 1 ? players[0]
            : players.Count == 0 && same.Count == 1 && same[0].Slots.Count == 1 ? same[0]
            : null;
        if (pick == null)
        {
            var names = string.Join(", ", same.SelectMany(s => s.IsFull ? s.Slots : new List<string> { s.Info.Slot }).Distinct());
            LogLine(T($"El servidor corre la seed {serverSeed}. En \"Mis seeds\" hay varios jugadores ({names}): escribe tu nombre y vuelve a comprobar.",
                      $"The server runs seed {serverSeed}. \"My seeds\" has several players for it ({names}): enter your name and check again."));
            return false;
        }
        LogLine(T("Instalando la seed de ese servidor desde \"Mis seeds\"...", "Installing that server's seed from \"My seeds\"..."));
        autoPicking = true;
        try { await InstallSaved(pick, play: false, keepServer: true); }
        finally { autoPicking = false; }
        return true;
    }

    async Task CheckServer(bool showOk)
    {
        var server = txtServer.Text.Trim();
        if (server.Length == 0)
        {
            DarkMsg.Show(this, T("Escribe el servidor, por ejemplo archipelago.gg:38281 o 123.45.67.89:38281.", "Enter the server, for example archipelago.gg:38281 or 123.45.67.89:38281."), T("Falta el servidor", "Missing server"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        LogLine("");
        (bool Ok, string Message) result = (false, null);
        var ran = await Run(() => result = Engine.CheckAgainstServer(server, txtSlot.Text.Trim()).GetAwaiter().GetResult());
        if (!ran || result.Message == null) return;
        LogLine((result.Ok ? "✔ " : "✖ ") + result.Message);
        SaveSettings();
        if (!result.Ok && !autoPicking && await PickSeedForServer(server))
            return;
        if (!result.Ok)
            DarkMsg.Show(this, result.Message, T("La seed no coincide", "Seed mismatch"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else if (showOk)
            DarkMsg.Show(this, result.Message, T("Seed correcta", "Correct seed"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ------------------------------------------------------ sala de AP

    async Task DownloadAndInstall()
    {
        var roomText = txtRoom.Text.Trim();
        var slot = txtSlot.Text.Trim();
        LogLine("");

        if (roomText.Length > 0 && !roomText.Contains("/room/") && roomText.Contains(':') && !roomText.StartsWith("http"))
        {
            txtServer.Text = roomText;
            txtRoom.Text = "";
            DarkMsg.Show(this,
                T("Eso es el servidor (host:puerto), no el link de una sala. Lo moví a \"Comprobar seed\".\n\n" +
                  "Con solo el puerto no se puede bajar la seed: el servidor de Archipelago no guarda tu .zip. " +
                  "Pídeselo al host (el tuyo o el AP_xxxx.zip completo) y usa \"Instalar desde .zip\". " +
                  "Después puedes pulsar \"Comprobar\".",
                  "That's the server (host:port), not a room link. I moved it to \"Seed check\".\n\n" +
                  "A port alone isn't enough to download the seed: the Archipelago server doesn't keep your .zip. " +
                  "Ask the host for it (yours or the full AP_xxxx.zip) and use \"Install from .zip\". " +
                  "Then you can press \"Check\"."),
                T("Falta el archivo de la seed", "Seed file needed"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!Uri.TryCreate(roomText, UriKind.Absolute, out var roomUri) || !roomUri.AbsolutePath.Contains("/room/"))
        {
            DarkMsg.Show(this,
                T("Pega el link de la sala, por ejemplo:\nhttps://archipelago.gg/room/AbCdEf123...\n\nSi tu host no tiene página web, usa \"Instalar desde .zip\".",
                  "Paste the room link, for example:\nhttps://archipelago.gg/room/AbCdEf123...\n\nIf your host has no web page, use \"Install from .zip\"."),
                T("Link de la sala", "Room link"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (slot.Length == 0)
        {
            DarkMsg.Show(this, T("Escribe tu nombre de jugador (slot) tal como aparece en la sala.", "Enter your player name (slot) exactly as it appears in the room."), T("Falta el nombre", "Missing name"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var roomId = roomUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).SkipWhile(s => s != "room").Skip(1).FirstOrDefault();
        var site = $"{roomUri.Scheme}://{roomUri.Authority}";
        string savedZip = null;
        string server = null;

        Engine.SeedInfo installed = null;
        var isWeb = false;
        var wasOn = StopClient();
        var ok = await Run(() =>
        {
            // Abrir la pagina de la sala la "despierta" si estaba dormida (asi el puerto queda activo).
            Engine.Log(T("Abriendo la sala...", "Opening the room..."));
            string page = null;
            try { page = Http.GetStringAsync(roomUri).Result; } catch { /* no es critico */ }

            using var statusResp = Http.GetAsync($"{site}/api/room_status/{roomId}").Result;
            var isWebhost = statusResp.IsSuccessStatusCode &&
                            statusResp.Content.Headers.ContentType?.MediaType == "application/json";
            if (!isWebhost)
            {
                // Lobby de Ionium (github.com/ionium-ap/Archipelago-lobby) u otro igual.
                if (page != null && page.Contains("data-yaml-id"))
                {
                    savedZip = DownloadFromLobby(page, site, roomId, slot);
                    installed = Engine.Apply(savedZip, slot);
                    server = installed.Server;
                    if (server == null)
                        Engine.Log(T("El lobby no puso el servidor en el archivo: escríbelo tú (lo da el organizador).", "The lobby didn't put the server in the file: enter it yourself (the organizer has it)."));
                    return;
                }
                throw new UserError(T($"No pude leer la sala ({(int)statusResp.StatusCode}). Revisa el link.\nSirven salas de archipelago.gg (o sitios iguales) y lobbies de Ionium.",
                                      $"Couldn't read the room ({(int)statusResp.StatusCode}). Check the link.\nWorks with archipelago.gg rooms (or similar sites) and Ionium lobbies."));
            }

            isWeb = true;
            Engine.Log(T("Consultando jugadores...", "Getting players..."));
            using var doc = JsonDocument.Parse(statusResp.Content.ReadAsStringAsync().Result);
            var rootEl = doc.RootElement;

            var players = rootEl.GetProperty("players").EnumerateArray()
                .Select((p, i) => (Id: i + 1, Name: p[0].GetString(), Game: p[1].GetString())).ToList();
            var me = players.FirstOrDefault(p => string.Equals(p.Name, slot, StringComparison.OrdinalIgnoreCase));
            if (me.Name == null)
                throw new UserError(T($"No hay ningún jugador llamado \"{slot}\" en la sala.\nJugadores: ", $"There's no player named \"{slot}\" in the room.\nPlayers: ") +
                                    string.Join(", ", players.Select(p => $"{p.Name} ({p.Game})")));
            if (me.Game != "Kingdom Hearts 2")
                throw new UserError(T($"\"{me.Name}\" juega {me.Game}, no Kingdom Hearts 2.", $"\"{me.Name}\" plays {me.Game}, not Kingdom Hearts 2."));

            if (rootEl.TryGetProperty("last_port", out var portEl) && portEl.ValueKind == JsonValueKind.Number && portEl.GetInt32() > 0)
                server = $"{roomUri.Host}:{portEl.GetInt32()}";

            var download = rootEl.GetProperty("downloads").EnumerateArray()
                .Where(d => d.GetProperty("slot").GetInt32() == me.Id)
                .Select(d => d.GetProperty("download").GetString())
                .FirstOrDefault()
                ?? throw new UserError(T($"La sala no tiene archivo de descarga para {me.Name}.", $"The room has no download for {me.Name}."));

            Engine.Log(T($"Descargando la seed de {me.Name}...", $"Downloading {me.Name}'s seed..."));
            using var fileResp = Http.GetAsync(new Uri(new Uri(site), download)).Result;
            if (!fileResp.IsSuccessStatusCode)
                throw new UserError(T($"No se pudo descargar la seed ({(int)fileResp.StatusCode}).", $"Couldn't download the seed ({(int)fileResp.StatusCode})."));
            var fileName = fileResp.Content.Headers.ContentDisposition?.FileNameStar
                           ?? fileResp.Content.Headers.ContentDisposition?.FileName
                           ?? $"kh2-{me.Name}-{roomId}.zip";
            fileName = string.Concat(fileName.Trim('"').Split(Path.GetInvalidFileNameChars()));
            if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) fileName += ".zip";
            savedZip = Path.Combine(Engine.SeedsDir, fileName);
            File.WriteAllBytes(savedZip, fileResp.Content.ReadAsByteArrayAsync().Result);
            Engine.Log(T("Guardada en ", "Saved to ") + savedZip);

            installed = Engine.Apply(savedZip, slot);
            server ??= installed.Server;
        });

        if (server != null)
        {
            txtServer.Text = server;
            LogLine(roomUri.Host.EndsWith("archipelago.gg", StringComparison.OrdinalIgnoreCase)
                ? T($"Servidor: {server}  (el puerto puede cambiar si la sala se duerme; vuelve a pulsar el botón para actualizarlo)",
                    $"Server: {server}  (the port can change if the room goes to sleep; press the button again to update it)")
                : T("Servidor: ", "Server: ") + server);
        }
        if (ok && isWeb && installed?.SeedName != null) settings["room-" + installed.SeedName] = roomUri.ToString();
        SaveSettings();
        if (ok)
            await AfterInstall(installed?.Slot ?? slot);
        else if (wasOn)
            ConnectClient(manual: false);
    }

    // ------------------------------------------------- lobby de Ionium
    //
    // La pagina de la sala es publica y tiene una fila por YAML:
    //   <tr ... data-yaml-id="ID"> <td>...<span class="player-name">Nombre</span>...</td> <td>Juego</td> ...
    // y el parche de cada jugador se baja de /room/<sala>/patch/<ID> (sin login).
    // El lobby escribe el servidor (host:puerto) dentro del archipelago.json del parche.

    static readonly Regex LobbyRowRx = new(@"<tr\b[^>]*\bdata-yaml-id=""([^""]+)""[^>]*>([\s\S]*?)</tr>", RegexOptions.IgnoreCase);
    static readonly Regex LobbyNameRx = new(@"class=""player-name""[^>]*>([^<]*)<", RegexOptions.IgnoreCase);
    static readonly Regex TdRx = new(@"<td\b[^>]*>([\s\S]*?)</td>", RegexOptions.IgnoreCase);

    static string HtmlText(string html) => WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")).Trim();

    static bool IsKh2(string game) =>
        game.Equals("Kingdom Hearts 2", StringComparison.OrdinalIgnoreCase) ||
        game.Equals("Kingdom Hearts II", StringComparison.OrdinalIgnoreCase);

    static string DownloadFromLobby(string page, string site, string roomId, string slot)
    {
        var rows = LobbyRowRx.Matches(page).Select(m =>
        {
            var name = LobbyNameRx.Match(m.Groups[2].Value);
            var tds = TdRx.Matches(m.Groups[2].Value);
            return (Id: m.Groups[1].Value,
                    Name: name.Success ? WebUtility.HtmlDecode(name.Groups[1].Value).Trim() : "",
                    Game: tds.Count > 1 ? HtmlText(tds[1].Groups[1].Value) : "");
        }).Where(r => r.Name.Length > 0).ToList();

        var kh2 = rows.Where(r => IsKh2(r.Game)).ToList();
        Engine.Log(T($"Lobby: {rows.Count} YAMLs, {kh2.Count} de Kingdom Hearts 2.", $"Lobby: {rows.Count} YAMLs, {kh2.Count} for Kingdom Hearts 2."));
        if (kh2.Count == 0)
            throw new UserError(T("En esa sala no hay ningún jugador de Kingdom Hearts 2.", "That room has no Kingdom Hearts 2 players."));
        var kh2Names = string.Join(", ", kh2.Select(r => r.Name));

        // Orden de prueba: nombre exacto primero; luego nombres parecidos (el lobby puede
        // recortar a 16 letras o usar {number}/{player}). Cada parche se comprueba por dentro.
        static string Norm(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        static string Stem(string s) => Norm(Regex.Replace(s, @"\{[^}]*\}", ""));
        List<(string Id, string Name, string Game)> tries;
        if (slot.Length == 0)
        {
            if (kh2.Count > 1)
                throw new UserError(T($"La sala tiene varios jugadores de KH2 ({kh2Names}).\nEscribe tu nombre (slot) para elegir el tuyo.", $"The room has several KH2 players ({kh2Names}).\nEnter your name (slot) to pick yours."));
            tries = kh2;
        }
        else
        {
            var n = Norm(slot);
            tries = kh2.Where(r => Norm(r.Name) == n)
                .Concat(kh2.Where(r => Norm(r.Name) != n && Stem(r.Name).Length > 0 &&
                                       (n.StartsWith(Stem(r.Name)) || Stem(r.Name).StartsWith(n))))
                .Take(4).ToList();
            if (tries.Count == 0)
                throw new UserError(T($"No hay ningún jugador de KH2 llamado \"{slot}\" en la sala.\nJugadores de KH2: {kh2Names}", $"There's no KH2 player named \"{slot}\" in the room.\nKH2 players: {kh2Names}"));
        }

        foreach (var row in tries)
        {
            Engine.Log(T($"Descargando el parche de {row.Name}...", $"Downloading {row.Name}'s patch..."));
            using var resp = Http.GetAsync($"{site}/room/{roomId}/patch/{row.Id}").Result;
            var bytes = resp.Content.ReadAsByteArrayAsync().Result;
            if (!resp.IsSuccessStatusCode || bytes.Length < 4 || bytes[0] != 'P' || bytes[1] != 'K')
                throw new UserError(T("La sala todavía no tiene parche para descargar.\n¿El organizador ya generó la partida? Si la subió a archipelago.gg, usa ese link.",
                                      "The room has no patch to download yet.\nHas the organizer generated the game? If it was uploaded to archipelago.gg, use that link."));
            var fileName = resp.Content.Headers.ContentDisposition?.FileNameStar
                           ?? resp.Content.Headers.ContentDisposition?.FileName
                           ?? $"kh2-{row.Name}-{roomId}.zip";
            fileName = string.Concat(fileName.Trim('"').Split(Path.GetInvalidFileNameChars()));
            var path = Path.Combine(Engine.SeedsDir, fileName);
            File.WriteAllBytes(path, bytes);

            var info = Engine.PeekSeed(path);
            if (info == null)
            {
                File.Delete(path);
                throw new UserError(T($"El parche de {row.Name} no es una seed de KH2.", $"{row.Name}'s patch isn't a KH2 seed."));
            }
            if (slot.Length == 0 || Engine.SameName(info.Slot, slot))
            {
                Engine.Log(T("Guardada en ", "Saved to ") + path);
                return path;
            }
            File.Delete(path);
        }
        throw new UserError(T($"No encontré la seed de \"{slot}\" en la sala.\nJugadores de KH2: {kh2Names}", $"Couldn't find \"{slot}\"'s seed in the room.\nKH2 players: {kh2Names}"));
    }

    // -------------------------------------------------------------- jugar

    async Task PlayGame()
    {
        LogLine("");
        if (Engine.CurrentSeed() == null &&
            DarkMsg.Show(this, T("No hay ninguna seed instalada. ¿Abrir KH2 sin seed?", "No seed is installed. Start KH2 without a seed?"), T("Sin seed", "No seed"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        RefreshMods(force: true);
        var problems = lastChecks.Where(c => c.Level == Engine.CheckLevel.Error).Select(c => "• " + c.Text).ToList();
        if (problems.Count > 0 &&
            DarkMsg.Show(this, T("La revisión de mods encontró problemas:\n\n", "The mod check found problems:\n\n") + string.Join("\n", problems) + T("\n\n¿Abrir el juego igual?", "\n\nStart the game anyway?"),
                T("Revisa tus mods", "Check your mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        if (!await Run(Engine.LaunchGame)) return;
        var auto = Engine.CurrentSeed() != null && Archipelago != null && (AutoConnect || Session.Active);
        LogLine(T("KH2 abriéndose. Esta seed tiene sus propias partidas: carga la tuya (o empieza una NUEVA si es la primera vez).",
                  "KH2 is starting. This seed has its own saves: load yours (or start a NEW game if it's the first time).") +
                (auto || Engine.CurrentSeed() == null ? "" : T(" Conecta tu KH2 Client.", " Connect your KH2 Client.")));
        if (auto && !Session.Active) ConnectClient(manual: false);
        SaveSettings();
    }

    // ------------------------------------------------- cliente de Archipelago

    static ClientSession Session => ClientSession.Current;
    static readonly Dictionary<string, string> passwords = new();   // por seed; solo en memoria
    ClientWindow clientWindow;

    bool AutoConnect => settings.GetValueOrDefault("client-auto") != "0";
    string Archipelago => ApClient.FindArchipelago(settings.GetValueOrDefault("archipelago"));

    // Lo mismo para la pagina de esta ventana y para la desacoplada.
    void WireClient(ClientPage page)
    {
        page.Auto = AutoConnect;
        page.Server.Text = txtServer.Text;
        page.Server.TextChanged += (_, _) => { if (txtServer.Text != page.Server.Text) txtServer.Text = page.Server.Text; };
        EventHandler copy = (_, _) => { if (page.Server.Text != txtServer.Text) page.Server.Text = txtServer.Text; };
        txtServer.TextChanged += copy;
        page.Disposed += (_, _) => txtServer.TextChanged -= copy;
        page.HintSortClicked += () => { settings["hints-sort"] = Session.HintSort.ToString(CultureInfo.InvariantCulture); SaveSettings(); };
        page.ConnectClicked += () => { if (Session.Active) Session.Disconnect(); else ConnectClient(manual: true); };
        page.AutoClicked += () => { settings["client-auto"] = page.Auto ? "1" : "0"; client.Auto = page.Auto; SaveSettings(); };
    }

    void UpdateClient()
    {
        client.Auto = AutoConnect;
        if (clientWindow != null) clientWindow.Page.Auto = AutoConnect;
        tabClient.Dot = ClientPage.Describe().Color;
    }

    void ShowPage(bool client)
    {
        if (client && clientWindow != null)   // esta en su propia ventana
        {
            if (clientWindow.WindowState == FormWindowState.Minimized) clientWindow.WindowState = FormWindowState.Normal;
            clientWindow.Activate();
            return;
        }
        var root = Controls[0];
        Theme.SendMessage(root.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
        try
        {
            tabSeeds.Selected = !client;
            tabClient.Selected = client;
            this.client.Visible = client;
            splitLog.Visible = !client;
        }
        finally { Theme.SendMessage(root.Handle, 0x000B, 1, IntPtr.Zero); }
        root.Invalidate(true);
        Update();
        ActiveControl = null;
        settings["page"] = client ? "client" : "seeds";
    }

    static bool StopClient()
    {
        var was = Session.Active;
        Session.Disconnect();
        return was;
    }

    void ConnectClient(bool manual)
    {
        var seed = Engine.CurrentSeed();
        if (seed == null)
        {
            if (manual) DarkMsg.Show(this, T("Primero instala una seed.", "Install a seed first."), "KH2 Client", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var folder = Archipelago;
        if (folder == null && manual) folder = AskArchipelago();
        if (folder == null) return;
        var slot = seed.Slot ?? txtSlot.Text.Trim();
        if (slot.Length == 0)
        {
            LogLine(T("Escribe tu nombre en \"Nombre (slot)\" para conectar el KH2 Client.", "Enter your name in \"Name (slot)\" to connect the KH2 Client."));
            return;
        }
        // La sala de esta seed; si no se sabe cual es, la del campo cuando es de archipelago.gg.
        var room = seed.SeedName != null ? settings.GetValueOrDefault("room-" + seed.SeedName) : null;
        if (room == null && Uri.TryCreate(txtRoom.Text.Trim(), UriKind.Absolute, out var typed) && typed.AbsolutePath.StartsWith("/room/") &&
            typed.Host.Equals("archipelago.gg", StringComparison.OrdinalIgnoreCase))
            room = typed.ToString();
        SaveSettings();
        Session.Connect(folder, new ClientTarget(seed.SeedName, slot, txtServer.Text.Trim(), room, passwords.GetValueOrDefault(seed.SeedName ?? "")));
    }

    string AskArchipelago()
    {
        if (DarkMsg.Show(this, T("No encuentro Archipelago en este PC. El launcher usa el KH2 Client que trae.\n\n¿Elegir la carpeta donde lo tienes?",
                                 "I can't find Archipelago on this PC. The launcher uses the KH2 Client that comes with it.\n\nPick the folder where you have it?"),
                "KH2 Client", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return null;
        using var pick = new FolderBrowserDialog { Description = T("Carpeta de Archipelago (donde está ArchipelagoLauncher.exe)", "Archipelago folder (where ArchipelagoLauncher.exe is)"), UseDescriptionForTitle = true };
        if (pick.ShowDialog(this) != DialogResult.OK) return null;
        if (!ApClient.IsArchipelago(pick.SelectedPath))
        {
            DarkMsg.Show(this, T("Esa carpeta no es una instalación de Archipelago.", "That folder isn't an Archipelago installation."), "KH2 Client", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
        settings["archipelago"] = pick.SelectedPath;
        SaveSettings();
        return pick.SelectedPath;
    }

    void OnAddressFound(string server)
    {
        txtServer.Text = server;
        if (Session.Target?.SeedName is { } seed) settings["server-" + seed] = server;
        SaveSettings();
    }

    void OnPasswordNeeded() => BeginInvoke(() =>
    {
        var seed = Engine.CurrentSeed()?.SeedName ?? "";
        if (AskPassword(wrong: passwords.ContainsKey(seed)) is not { } password) return;
        passwords[seed] = password;
        ConnectClient(manual: true);
    });

    // La contraseña de la sala: solo se usa para conectar, no se guarda en disco.
    string AskPassword(bool wrong)
    {
        using var dlg = new Form
        {
            Text = T("Contraseña de la sala", "Room password"), BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18), Icon = Icon
        };
        dlg.HandleCreated += (_, _) => Theme.DarkTitleBar(dlg);
        var box = new Field("", password: true) { Width = 340, BackColor = Theme.Bg };
        var ok = new FlatBtn { Text = T("Conectar", "Connect"), Primary = true, Font = Theme.Bold, BackColor = Theme.Bg, DialogResult = DialogResult.OK };
        var cancel = new FlatBtn { Text = T("Cancelar", "Cancel"), BackColor = Theme.Bg, DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Bg, Margin = new Padding(0, 10, 0, 0) };
        row.Controls.AddRange(new Control[] { ok, cancel });
        var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Dock = DockStyle.Fill };
        panel.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = wrong ? Theme.Warn : Theme.Text, Margin = new Padding(0, 0, 0, 8),
            Text = wrong ? T("Esa contraseña no es. Prueba otra vez:", "That password is wrong. Try again:") : T("La sala pide contraseña. No se guarda en el disco.", "The room asks for a password. It isn't saved to disk.")
        });
        panel.Controls.Add(box);
        panel.Controls.Add(row);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        Theme.Prepare(dlg);
        dlg.Shown += (_, _) => box.Box.Focus();
        return dlg.ShowDialog(this) == DialogResult.OK && box.Box.Text.Length > 0 ? box.Box.Text : null;
    }

    // Puerto actual de una sala web. Abrir la pagina la despierta si estaba dormida.
    static async Task<string> RoomPort(string room)
    {
        var uri = new Uri(room);
        var id = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
        try { (await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead)).Dispose(); } catch (HttpRequestException) { }
        using var doc = JsonDocument.Parse(await Http.GetStringAsync($"{uri.Scheme}://{uri.Authority}/api/room_status/{id}"));
        return doc.RootElement.TryGetProperty("last_port", out var port) && port.ValueKind == JsonValueKind.Number && port.GetInt32() > 0 ? $"{uri.Host}:{port.GetInt32()}" : null;
    }

    // ------------------------------------------------- cliente en otra ventana

    void DetachClient(bool detach)
    {
        settings["client-detached"] = detach ? "1" : "0";
        if (!detach)
        {
            if (clientWindow is not { } old) return;
            KeepClientBounds(old);
            clientWindow = null;
            client.Split.Ratio = old.Page.Split.Ratio;
            old.Close();
            ShowPage(client: true);
            SaveSettings();
            return;
        }
        if (clientWindow != null) { clientWindow.Activate(); return; }
        ShowPage(client: false);
        var w = new ClientWindow();
        WireClient(w.Page);
        w.Page.DetachClicked += () => DetachClient(false);
        w.Page.Split.RatioChanged += () => { settings["split-client"] = w.Page.Split.Ratio.ToString("0.###", CultureInfo.InvariantCulture); SaveSettings(); };
        w.ZoomKey += ChangeZoom;
        // Cerrarla con la X la vuelve a poner en el launcher.
        w.FormClosing += (_, e) => { if (clientWindow == w && e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall or CloseReason.FormOwnerClosing)) { e.Cancel = true; BeginInvoke(() => DetachClient(false)); } };
        var saved = (settings.GetValueOrDefault("client-window") ?? "").Split(',').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        var bounds = saved.Length == 4 && saved[2] > 200 && saved[3] > 150 ? new Rectangle(saved[0], saved[1], saved[2], saved[3]) : Rectangle.Empty;
        Theme.Cloak(w, true);
        w.Show();
        if (bounds != Rectangle.Empty && Screen.AllScreens.Any(s => { var i = Rectangle.Intersect(s.WorkingArea, bounds); return i.Width > 100 && i.Height > 60; }))
        {
            w.Bounds = bounds;
            if (w.Size != bounds.Size) w.Bounds = bounds;   // la primera pudo cambiarla de monitor (y de escala)
        }
        w.Page.Split.Ratio = client.Split.Ratio;
        Theme.Cloak(w, false);
        clientWindow = w;
        SaveSettings();
    }

    void KeepClientBounds(ClientWindow w)
    {
        var b = w.WindowState == FormWindowState.Normal ? w.Bounds : w.RestoreBounds;
        settings["client-window"] = $"{b.X},{b.Y},{b.Width},{b.Height}";
    }

    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FastSeed", "1.0"));
        return h;
    }
}
