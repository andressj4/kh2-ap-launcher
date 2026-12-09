using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace FastSeed;

internal static class UiProgram
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        // Init antes de crear la ventana: asi el idioma ya esta elegido al armar los controles.
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        while (true)
        {
            try { Engine.Init(args); break; }
            catch (OpenKhNotFound e)
            {
                // Primera vez en una carpeta nueva: preguntar donde esta el Mods Manager y recordarlo.
                MessageBox.Show(e.Message, "KH2 Archipelago", MessageBoxButtons.OK, MessageBoxIcon.Information);
                using var dlg = new OpenFileDialog
                {
                    Title = Engine.T("¿Dónde está OpenKh.Tools.ModsManager.exe?", "Where is OpenKh.Tools.ModsManager.exe?"),
                    Filter = "OpenKh.Tools.ModsManager.exe|OpenKh.Tools.ModsManager.exe"
                };
                if (dlg.ShowDialog() != DialogResult.OK) return;
                Engine.SaveOpenKhFolder(Path.GetDirectoryName(dlg.FileName));
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "KH2 Archipelago", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        Application.Run(new MainForm());
    }
}

public sealed class MainForm : Form
{
    static readonly HttpClient Http = CreateHttp();
    static string T(string es, string en) => Engine.T(es, en);

    readonly Field fRoom = new(T("archipelago.gg/room/...   o   ap-lobby.ionium.us/room/...", "archipelago.gg/room/...   or   ap-lobby.ionium.us/room/..."));
    readonly Field fSlot = new(T("Tu nombre de jugador", "Your player name"));
    readonly Field fServer = new(T("host:puerto     ej: archipelago.gg:38281", "host:port     e.g. archipelago.gg:38281"));
    TextBox txtRoom => fRoom.Box;
    TextBox txtSlot => fSlot.Box;
    TextBox txtServer => fServer.Box;

    readonly Label lblStatus = new() { AutoSize = true, Font = Theme.Bold, ForeColor = Theme.Text, BackColor = Theme.Bg, Margin = new Padding(0, 8, 0, 0) };
    readonly Label lblDot = new() { AutoSize = true, Text = "●", Font = new Font("Segoe UI", 12f), ForeColor = Theme.Muted, BackColor = Theme.Bg, Margin = new Padding(0, 5, 2, 0) };
    readonly TextBox txtLog = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = Theme.Mono,
        BackColor = Theme.Card, ForeColor = Color.FromArgb(178, 188, 210), BorderStyle = BorderStyle.None
    };
    readonly List<Button> busyButtons = new();
    readonly Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase);
    string settingsFile;

    public MainForm()
    {
        Text = "KH2 Archipelago · Seeds";
        Font = Theme.Base;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        MinimumSize = new Size(1150, 780);
        Size = new Size(Math.Min(1440, Screen.PrimaryScreen.WorkingArea.Width - 40), Math.Min(1000, Screen.PrimaryScreen.WorkingArea.Height - 40));
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
        Theme.DarkScrollbars(txtLog);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(18, 10, 18, 16), BackColor = Theme.Bg };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        Controls.Add(root);

        // ---- encabezado: titulo + estado
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var logo = new PictureBox { Size = new Size(40, 40), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 2, 12, 0), BackColor = Theme.Bg };
        try { logo.Image = Icon?.ToBitmap(); } catch { }
        var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
        titles.Controls.Add(new Label { Text = "KH2 Archipelago", Font = new Font("Segoe UI Semibold", 17f), ForeColor = Theme.Text, AutoSize = true, Margin = Padding.Empty });
        var statusRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
        statusRow.Controls.Add(lblDot);
        statusRow.Controls.Add(lblStatus);
        titles.Controls.Add(statusRow);
        var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
        head.Controls.Add(logo);
        head.Controls.Add(titles);
        header.Controls.Add(head, 0, 0);
        // ---- jugar (arriba a la derecha, siempre a la vista)
        var play = Btn(T("▶   Jugar KH2", "▶   Play KH2"), async () => await PlayGame(), busy: true, primary: true);
        play.Font = Theme.Big;
        play.Padding = new Padding(30, 9, 30, 9);
        play.Margin = new Padding(8, 6, 0, 0);
        play.BackColor = Theme.Bg;
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = Padding.Empty };
        foreach (var b in new[] {
                     Btn("Mods Manager", () => Launch(Path.Combine(Engine.OpenKhRoot, "OpenKh.Tools.ModsManager.exe"))) })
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
        new ToolTip().SetToolTip(play, T("Abre KH2 con tus mods (igual que Run Only). Después conecta tu KH2 Client.", "Starts KH2 with your mods (same as Run Only). Then connect your KH2 Client."));
        header.Controls.Add(tools, 1, 0);
        root.Controls.Add(header, 0, 0);
        root.SetColumnSpan(header, 2);

        var left = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 8, 0) };
        Theme.DarkScrollbars(left);
        root.Controls.Add(left, 0, 1);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Bg, Margin = new Padding(8, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        root.Controls.Add(right, 1, 1);

        var logCard = new Card(T("Registro", "Log"), fill: true) { Margin = new Padding(0, 4, 0, 0), Padding = new Padding(16, 8, 10, 10) };
        logCard.Body.Controls.Add(txtLog);
        root.Controls.Add(logCard, 0, 2);
        root.SetColumnSpan(logCard, 2);

        BuildSavedSeeds(right);
        BuildModCheck(right);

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
            Small(Btn(T("Copiar servidor", "Copy server"), () => Copy(txtServer.Text, T("Servidor", "Server"))))));
        AddRow(tCheck, "", Hint(T("Mira que la seed instalada sea la que corre en ese servidor (y que sea la de tu nombre). " +
                                  "Si hay servidor, se comprueba solo al instalar. Las salas web lo rellenan solas.",
                                  "Makes sure the installed seed is the one running on that server (and that it's yours). " +
                                  "If a server is set, it's checked automatically after installing. Web rooms fill it in for you.")));
        cCheck.Body.Controls.Add(tCheck);
        AddLeft(cCheck);

        // Arrastrar un .zip a la ventana lo instala.
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await InstallZip(files[0]);
        };


        void AddLeft(Control c) { left.Controls.Add(c); c.BringToFront(); }
        Load += (_, _) => OnLoaded();
        FormClosing += (_, _) => SaveSettings();
    }

    // ------------------------------------------------------------ helpers UI

    static TableLayoutPanel Grid()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = Theme.Card };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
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
        MaximumSize = new Size(520, 0), Margin = new Padding(0, 4, 0, 2)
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

    void LogLine(string s)
    {
        if (InvokeRequired) { BeginInvoke(() => LogLine(s)); return; }
        txtLog.AppendText(s.Replace("\n", Environment.NewLine) + Environment.NewLine);
    }

    void SetBusy(bool busy)
    {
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

    void BuildSavedSeeds(TableLayoutPanel parent)
    {
        var card = new Card(T("Mis seeds", "My seeds"), fill: true);
        lvSeeds.Columns.Add("", 28);
        lvSeeds.Columns.Add(T("Jugador", "Player"), 130);
        lvSeeds.Columns.Add("Seed", 205);
        lvSeeds.Columns.Add(T("Servidor", "Server"), 125);
        lvSeeds.Columns.Add(T("Fecha", "Date"), 100);
        lvSeeds.DoubleClick += async (_, _) => { if (SelectedSeed() is { } s) await InstallSaved(s, play: false); };
        lvSeeds.KeyDown += async (_, e) =>
        {
            if (SelectedSeed() is not { } s) return;
            if (e.KeyCode == Keys.Delete) { e.Handled = true; DeleteSaved(s); }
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
        var miSetServer = Item(T("Guardar el servidor de la izquierda para esta seed", "Save the server on the left for this seed"), () =>
        {
            if (SelectedSeed() is not { } s) return;
            if (txtServer.Text.Trim().Length == 0) { LogLine(T("Escribe primero el servidor.", "Enter the server first.")); return; }
            Engine.RememberServer(s.Path, txtServer.Text.Trim());
            LogLine(T($"Servidor {txtServer.Text.Trim()} guardado para {Path.GetFileName(s.Path)}.", $"Server {txtServer.Text.Trim()} saved for {Path.GetFileName(s.Path)}."));
            RefreshSeeds();
        });
        var miShow = Item(T("Mostrar en la carpeta", "Show in folder"), () => { if (SelectedSeed() is { } s) Process.Start("explorer.exe", $"/select,\"{s.Path}\""); });
        var miDelete = Item(T("Borrar (a la papelera)", "Delete (to Recycle Bin)"), () => { if (SelectedSeed() is { } s) DeleteSaved(s); });
        miDelete.ForeColor = Theme.Err;
        miDelete.ShortcutKeyDisplayString = T("Supr", "Del");
        menu.Items.AddRange(new ToolStripItem[] { miInstall, miPlay, new ToolStripSeparator(), miServer, miSlot, miSetServer, miShow, new ToolStripSeparator(), miDelete });
        menu.Opening += (_, e) =>
        {
            var s = SelectedSeed();
            if (s == null) { e.Cancel = true; return; }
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
            Btn(T("Quitar seed", "Remove seed"), async () => await Run(Engine.Remove), busy: true),
            Btn(T("Abrir carpeta", "Open folder"), () => OpenPath(Engine.SeedsDir)));
        buttons.Dock = DockStyle.Bottom;
        var hint = Hint(T("Doble clic o Enter para cambiar a esa seed (2-3 s, sin Build). Clic derecho para más opciones.  ▶ = instalada",
                        "Double-click or Enter switches to that seed (2-3 s, no Build). Right-click for more options.  ▶ = installed"));
        hint.Dock = DockStyle.Bottom;
        hint.MaximumSize = new Size(560, 0);
        hint.Padding = new Padding(0, 6, 0, 2);
        card.Body.Controls.Add(lvSeeds);
        card.Body.Controls.Add(hint);
        card.Body.Controls.Add(buttons);
        parent.Controls.Add(card, 0, 0);
    }

    static Button Small(Button b) { b.Font = Theme.Small; b.Padding = new Padding(8, 2, 8, 2); return b; }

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
            lblEmpty.Location = new Point(34, 44);
        }
        lblEmpty.Visible = lvSeeds.Items.Count == 0;
        lvSeeds.EndUpdate();
        lvSeeds.FillLastColumn();
    }

    async Task InstallSaved(Engine.SavedSeed s, bool play)
    {
        if (!s.IsFull && s.Info.Slot != null)
            txtSlot.Text = s.Info.Slot;
        else if (s.IsFull && txtSlot.Text.Trim().Length == 0 && s.Slots.Count > 1)
        {
            MessageBox.Show(this, T("Es el zip de la sala con todos los jugadores; tiene varios de KH2 (", "This is the full room zip with every player; it has several KH2 players (") + string.Join(", ", s.Slots) +
                                  T(").\nEscribe tu nombre en \"Nombre (slot)\" y vuelve a intentarlo.", ").\nEnter your name in \"Name (slot)\" and try again."), T("¿Cuál jugador?", "Which player?"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (s.Info.Server != null)
            txtServer.Text = s.Info.Server;
        var before = Engine.CurrentSeed()?.FileName;
        if (before != null && before.Equals(Path.GetFileName(s.Path), StringComparison.OrdinalIgnoreCase) && !s.IsFull)
            LogLine(T("Esa seed ya está instalada.", "That seed is already installed."));
        else
            await InstallZip(s.Path);
        if (play && Engine.CurrentSeed() != null)
            await PlayGame();
    }

    void DeleteSaved(Engine.SavedSeed s)
    {
        var installed = Path.GetFileName(s.Path).Equals(Engine.CurrentSeed()?.FileName, StringComparison.OrdinalIgnoreCase);
        var msg = T("¿Mandar a la papelera esta seed?", "Send this seed to the Recycle Bin?") + $"\n\n{Path.GetFileName(s.Path)}" +
                  (installed ? T("\n\nEs la seed instalada: seguirá instalada hasta que cambies de seed o la quites.", "\n\nIt's the installed seed: it stays installed until you switch seeds or remove it.") : "");
        if (MessageBox.Show(this, msg, T("Borrar seed", "Delete seed"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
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

    readonly DarkList lvMods = new() { Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.None };
    Card cMods;
    DateTime modsListStamp;

    void BuildModCheck(TableLayoutPanel parent)
    {
        cMods = new Card(T("Mods de Archipelago", "Archipelago mods"), fill: true) { Margin = new Padding(0) };
        lvMods.Columns.Add("", 560);
        lvMods.SmallImageList = new ImageList { ImageSize = new Size(1, 26) };
        btnFixMods = (FlatBtn)Btn(T("Arreglar mods", "Fix mods"), FixMods, busy: true);
        btnInstallMods = (FlatBtn)Btn(T("Instalar mods…", "Install mods…"), async () => await InstallModsDialog(), busy: true);
        var buttons = Flow(btnFixMods, btnInstallMods, Btn(T("Revisar de nuevo", "Check again"), () => RefreshMods(force: true)));
        buttons.Dock = DockStyle.Bottom;
        new ToolTip().SetToolTip(btnFixMods, T("Ordena la lista (GoA ROM al final), activa los obligatorios, saca seeds y conflictos.",
                                               "Sorts the list (GoA ROM last), enables required mods, removes seeds and conflicts."));
        new ToolTip().SetToolTip(btnInstallMods, T("Descarga de GitHub los mods de Archipelago que falten (también los opcionales).",
                                                   "Downloads missing Archipelago mods from GitHub (optional ones too)."));
        cMods.Body.Controls.Add(lvMods);
        cMods.Body.Controls.Add(buttons);
        parent.Controls.Add(cMods, 0, 1);
        // Al volver a esta ventana (p. ej. desde el Mods Manager) se revisa otra vez si cambio la lista de mods.
        Activated += (_, _) => { RefreshMods(force: false); RefreshSeeds(); };
    }

    List<Engine.SetupCheck> lastChecks = new();
    FlatBtn btnFixMods, btnInstallMods;

    // Despues de cambiar la lista hay que hacer Build en el Mods Manager (FastSeed no compila los mods).
    void AfterModListChange()
    {
        RefreshMods(force: true);
        if (MessageBox.Show(this,
                T("Lista de mods actualizada.\n\nAhora abre el Mods Manager y haz Mod Loader → Build Only (sin seed). " +
                  "Después vuelve aquí y reinstala tu seed desde \"Mis seeds\" (doble clic).\n\n¿Abrir el Mods Manager?",
                  "Mod list updated.\n\nNow open the Mods Manager and do Mod Loader → Build Only (without a seed). " +
                  "Then come back and reinstall your seed from \"My seeds\" (double-click).\n\nOpen the Mods Manager?"),
                T("Falta el Build", "Build needed"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Launch(Path.Combine(Engine.OpenKhRoot, "OpenKh.Tools.ModsManager.exe"));
    }

    bool EnsureManagerClosed()
    {
        while (Engine.ModsManagerRunning())
        {
            if (MessageBox.Show(this, T("Cierra el Mods Manager para poder cambiar su lista de mods y pulsa Reintentar.",
                                        "Close the Mods Manager so its mod list can be changed, then press Retry."),
                    "Mods Manager", MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry)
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
            MessageBox.Show(this, msg, T("Arreglar mods", "Fix mods"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, T("Se harán estos cambios en la lista del Mods Manager:\n\n", "These changes will be made to the Mods Manager list:\n\n") +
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
        catch (Exception e) { LogLine("⚠ " + e.Message); MessageBox.Show(this, e.Message, T("Atención", "Heads up"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        AfterModListChange();
    }

    async Task InstallModsDialog()
    {
        var status = Engine.ApModStatus().Where(s => s.Order is null or < 0).ToList();
        if (status.Count == 0)
        {
            LogLine(T("Todos los mods de Archipelago ya están instalados y activados.", "All Archipelago mods are already installed and enabled."));
            MessageBox.Show(this, T("Todos los mods de Archipelago ya están instalados y activados.", "All Archipelago mods are already installed and enabled."),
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
            Text = T("Se descargan de GitHub en la carpeta de mods del Mods Manager (igual que su botón +) y se activan en el orden correcto.",
                     "They're downloaded from GitHub into the Mods Manager's mods folder (same as its + button) and enabled in the right order.")
        });
        var boxes = new List<(CheckBox Box, Engine.KnownMod Mod, bool Installed)>();
        foreach (var (mod, order) in status)
        {
            var state = order == null ? T("no instalado", "not installed") : T("instalado, desactivado", "installed, disabled");
            var kind = mod.Required ? T("obligatorio", "required") : T("opcional", "optional");
            var cb = new CheckBox
            {
                AutoSize = true, ForeColor = Theme.Text, BackColor = Theme.Bg, Checked = mod.Required, Margin = new Padding(0, 4, 0, 0),
                Text = $"{mod.Label}  ({kind}, {state})"
            };
            panel.Controls.Add(cb);
            panel.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(20, 0, 0, 4),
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

    void RefreshMods(bool force)
    {
        if (Engine.OpenKhRoot == null) return;
        var list = Path.Combine(Engine.OpenKhRoot, "mods-KH2.txt");
        var stamp = File.Exists(list) ? File.GetLastWriteTimeUtc(list) : DateTime.MinValue;
        if (!force && stamp == modsListStamp && lastChecks.Count > 0) return;
        modsListStamp = stamp;
        try { lastChecks = Engine.CheckSetup(); }
        catch (Exception e) { lastChecks = new() { new(Engine.CheckLevel.Error, T("No pude revisar: ", "Couldn't check: ") + e.Message) }; }

        lvMods.BeginUpdate();
        lvMods.Items.Clear();
        foreach (var c in lastChecks.OrderBy(c => c.Level switch { Engine.CheckLevel.Error => 0, Engine.CheckLevel.Warn => 1, Engine.CheckLevel.Ok => 2, _ => 3 }))
        {
            var (mark, color) = c.Level switch
            {
                Engine.CheckLevel.Ok => ("✔  ", Theme.Ok),
                Engine.CheckLevel.Warn => ("⚠  ", Theme.Warn),
                Engine.CheckLevel.Info => ("–  ", Theme.Muted),
                _ => ("✖  ", Theme.Err)
            };
            lvMods.Items.Add(new ListViewItem(mark + c.Text) { ForeColor = color, ToolTipText = c.Text });
        }
        lvMods.ShowItemToolTips = true;
        lvMods.EndUpdate();
        lvMods.FillLastColumn();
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
            btnFixMods.Invalidate();
            btnInstallMods.Invalidate();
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
            MessageBox.Show(this, e.Message, T("Atención", "Heads up"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch (Exception e)
        {
            LogLine("ERROR: " + e);
            MessageBox.Show(this, e.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
            if (args.Length > 0) LogLine(T("Opciones: ", "Options: ") + string.Join(" ", args));
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, "FastSeed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        settingsFile = Path.Combine(Engine.StateDir, "ui-settings.txt");
        LoadSettings();
        txtRoom.Text = settings.GetValueOrDefault("room", "");
        txtSlot.Text = settings.GetValueOrDefault("slot", "");
        txtServer.Text = settings.GetValueOrDefault("server", "");
        RefreshStatus();
        RefreshMods(force: true);
        LogLine(T("Listo. Escribe tu nombre e instala la seed (link de la sala o .zip), o elige una de \"Mis seeds\".",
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
        if ((code == "en") == Engine.English) return;
        settings["lang"] = code;
        SaveSettings();
        Application.Restart();   // vuelve a abrir la ventana (con las mismas opciones) en el idioma nuevo
    }

    // La contraseña no se guarda en disco.
    void SaveSettings()
    {
        if (settingsFile == null) return;
        settings["room"] = txtRoom.Text.Trim();
        settings["slot"] = txtSlot.Text.Trim();
        settings["server"] = txtServer.Text.Trim();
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
        var ok = await Run(() => info = Engine.Apply(file, slot));
        if (!ok) return;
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
        if (txtServer.Text.Trim().Length > 0)
            await CheckServer(showOk: false);
        else
            LogLine(T("Opcional: pon el servidor en \"2 · Comprobar seed\" para confirmar que es la partida correcta.",
                      "Optional: enter the server in \"2 · Seed check\" to confirm it's the right game."));
    }

    // ------------------------------------------------- comprobar servidor

    async Task CheckServer(bool showOk)
    {
        var server = txtServer.Text.Trim();
        if (server.Length == 0)
        {
            MessageBox.Show(this, T("Escribe el servidor, por ejemplo archipelago.gg:38281 o 123.45.67.89:38281.", "Enter the server, for example archipelago.gg:38281 or 123.45.67.89:38281."), T("Falta el servidor", "Missing server"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        LogLine("");
        (bool Ok, string Message) result = (false, null);
        var ran = await Run(() => result = Engine.CheckAgainstServer(server, txtSlot.Text.Trim()).GetAwaiter().GetResult());
        if (!ran || result.Message == null) return;
        LogLine((result.Ok ? "✔ " : "✖ ") + result.Message);
        if (result.Ok)
        {
            Engine.RememberServer(Engine.CurrentSeed()?.FileName, server);
            RefreshSeeds();
        }
        SaveSettings();
        if (!result.Ok)
            MessageBox.Show(this, result.Message, T("La seed no coincide", "Seed mismatch"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else if (showOk)
            MessageBox.Show(this, result.Message, T("Seed correcta", "Correct seed"), MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            MessageBox.Show(this,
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
            MessageBox.Show(this,
                T("Pega el link de la sala, por ejemplo:\nhttps://archipelago.gg/room/AbCdEf123...\n\nSi tu host no tiene página web, usa \"Instalar desde .zip\".",
                  "Paste the room link, for example:\nhttps://archipelago.gg/room/AbCdEf123...\n\nIf your host has no web page, use \"Install from .zip\"."),
                T("Link de la sala", "Room link"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (slot.Length == 0)
        {
            MessageBox.Show(this, T("Escribe tu nombre de jugador (slot) tal como aparece en la sala.", "Enter your player name (slot) exactly as it appears in the room."), T("Falta el nombre", "Missing name"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var roomId = roomUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).SkipWhile(s => s != "room").Skip(1).FirstOrDefault();
        var site = $"{roomUri.Scheme}://{roomUri.Authority}";
        string savedZip = null;
        string server = null;

        Engine.SeedInfo installed = null;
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
        SaveSettings();
        if (ok)
            await AfterInstall(installed?.Slot ?? slot);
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
            MessageBox.Show(this, T("No hay ninguna seed instalada. ¿Abrir KH2 sin seed?", "No seed is installed. Start KH2 without a seed?"), T("Sin seed", "No seed"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        RefreshMods(force: true);
        var problems = lastChecks.Where(c => c.Level == Engine.CheckLevel.Error).Select(c => "• " + c.Text).ToList();
        if (problems.Count > 0 &&
            MessageBox.Show(this, T("La revisión de mods encontró problemas:\n\n", "The mod check found problems:\n\n") + string.Join("\n", problems) + T("\n\n¿Abrir el juego igual?", "\n\nStart the game anyway?"),
                T("Revisa tus mods", "Check your mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        if (!await Run(Engine.LaunchGame)) return;
        LogLine(T("KH2 abriéndose. Empieza una partida NUEVA si acabas de cambiar de seed, y conecta tu KH2 Client.",
                  "KH2 is starting. Start a NEW game if you just switched seeds, and connect your KH2 Client."));
        SaveSettings();
    }

    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FastSeed", "1.0"));
        return h;
    }
}
