using System.Text.Json;

namespace FastSeed;

/// <summary>Which game to connect to. Room is its web page, where the current port can be read again.</summary>
record ClientTarget(string SeedName, string Slot, string Server, string Room, string Password);

[Flags] enum LineSource { Launcher = 1, Client = 2, Both = 3 }

/// <summary>One line of the log, in pieces with their color.</summary>
record LogEntry(LineSource Source, (string Text, Color Color)[] Parts);

record ApHint(string Item, string Location, string Receiver, string Finder, string Entrance, bool Mine, bool Here, bool Found, int Status);

/// <summary>
/// The log and the KH2 Client connection. There is one for the whole program: the windows only show it, so
/// changing the language or detaching the log doesn't lose anything. Everything here runs on the UI thread.
/// </summary>
sealed class ClientSession
{
    public static readonly ClientSession Current = new();
    static string T(string es, string en) => Engine.T(es, en);
    static readonly Color TextColor = Color.FromArgb(178, 188, 210);

    readonly SynchronizationContext ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
    readonly int uiThread = Environment.CurrentManagedThreadId;

    void OnUi(Action a)
    {
        if (Environment.CurrentManagedThreadId == uiThread) a();
        else ui.Post(_ => a(), null);
    }

    // ------------------------------------------------------------- log

    const int MaxLines = 4000;
    public readonly List<LogEntry> Lines = new();
    public event Action<LogEntry> LineAdded;

    void Add(LogEntry e)
    {
        Lines.Add(e);
        if (Lines.Count > MaxLines) Lines.RemoveRange(0, MaxLines / 4);
        LineAdded?.Invoke(e);
    }

    /// <summary>A line of the launcher. Can be called from any thread.</summary>
    public void Log(string text) => OnUi(() => Add(new LogEntry(LineSource.Launcher, new[] { (text, TextColor) })));

    void ClientLine(string text, Color? color = null, bool both = false) => Add(new LogEntry(both ? LineSource.Both : LineSource.Client, new[] { (text, color ?? TextColor) }));

    // ------------------------------------------------------------- connection

    public enum Status { Off, Starting, Searching, Connecting, Connected, Waiting, Failed }

    public Status State { get; private set; }
    /// <summary>Why it failed or what it is waiting for.</summary>
    public string Detail { get; private set; } = "";
    public bool GameOpen { get; private set; }
    public int? HintPoints { get; private set; }
    public int? HintCost { get; private set; }     // percentage
    public int Checked { get; private set; }
    public int Total { get; private set; }
    public string Version { get; private set; } = "";
    public List<ApHint> Hints { get; private set; } = new();
    public string[] ItemNames { get; private set; } = Array.Empty<string>();
    public string[] LocationNames { get; private set; } = Array.Empty<string>();
    public ClientTarget Target { get; private set; }

    /// <summary>Points one hint costs (Archipelago's own formula).</summary>
    public int? HintPrice => HintCost is { } c && Total > 0 ? (c == 0 ? 0 : Math.Max(1, (int)(c * 0.01 * Total))) : null;

    public bool Active => Target != null;
    public bool Joined => State == Status.Connected;

    public event Action Changed;
    public event Action HintsChanged;
    /// <summary>Column the hints are sorted by (see DarkList.SortedBy); shared by the tab and the detached window.</summary>
    public int HintSort { get => hintSort; set { if (hintSort == value) return; hintSort = value; HintsChanged?.Invoke(); } }
    int hintSort;
    public event Action<string> AddressFound;
    public event Action PasswordNeeded;

    /// <summary>Set by the main window: the current port of a room web page (opening it also wakes the room up).</summary>
    public Func<string, Task<string>> AskRoom;

    ApClient client;
    TaskCompletionSource ready;
    string clientFor;        // the official client keeps the first seed and player it joins until it is closed
    string address;
    int attempt;             // changes whenever an earlier attempt must stop
    bool lossTold, waitTold;

    void Set(Status s, string detail = "")
    {
        State = s;
        Detail = detail;
        if (s != Status.Connected) { HintPoints = HintCost = null; Checked = Total = 0; }
        Changed?.Invoke();
    }

    public void Connect(string archipelago, ClientTarget target)
    {
        var id = $"{target.SeedName}\n{target.Slot}\n{target.Password}";
        if (client != null && clientFor != id) Close();
        if (Target == null || Target.SeedName != target.SeedName || Target.Slot != target.Slot)
        {
            Hints = new();
            address = null;
            HintsChanged?.Invoke();
        }
        Target = target;
        lossTold = waitTold = false;
        clientFor = id;
        _ = Run(archipelago, target, ++attempt);
    }

    public void Disconnect()
    {
        var was = Active;
        Target = null;
        attempt++;
        Close();
        if (was || State == Status.Failed) Set(Status.Off);
    }

    void Close()
    {
        var old = client;
        client = null;
        clientFor = null;
        GameOpen = false;
        if (old == null) return;
        old.Received -= OnReceived;
        old.Exited -= OnExited;
        old.Stop();
    }

    void Fail(string why)
    {
        Target = null;
        attempt++;
        Close();
        ClientLine("✖ KH2 Client: " + why, Theme.Err, both: true);
        Set(Status.Failed, why);
    }

    async Task Run(string archipelago, ClientTarget t, int mine, int waited = 0)
    {
        try
        {
            if (client == null)
            {
                Set(Status.Starting);
                ClientLine(T("Abriendo el KH2 Client de Archipelago...", "Starting Archipelago's KH2 Client..."));
                ready = new TaskCompletionSource();
                client = new ApClient(archipelago);
                client.Received += OnReceived;
                client.Exited += OnExited;
                client.Start();
            }
            var opening = ready.Task;
            // Look for the server while the client loads.
            var waits = new[] { 0, 3, 5, 8, 15, 30 };
            for (var n = waited; ; n++)
            {
                await Task.Delay(waits[Math.Min(n, waits.Length - 1)] * 1000);
                if (mine != attempt) return;
                if (State != Status.Waiting) Set(Status.Searching);
                var (found, other) = await FindServer(t);
                if (mine != attempt) return;
                if (found != null)
                {
                    if (found != address && address != null && lossTold)
                        ClientLine(T($"La sala cambió de puerto: ahora es {found}.", $"The room changed port: it is now {found}."), Theme.Gold);
                    if (!await Opened(opening)) { if (mine == attempt) Fail(T("El KH2 Client no terminó de abrir.", "The KH2 Client didn't finish starting.")); return; }
                    if (mine != attempt) return;
                    address = found;
                    AddressFound?.Invoke(found);
                    Set(Status.Connecting);
                    client.Connect(found, t.Slot, t.Password);
                    return;
                }
                if (t.Room == null && other != null)
                {
                    Fail(T($"{t.Server} es de otra partida (seed {other}). Seguramente cambió el puerto: escribe el nuevo en \"Servidor\" y pulsa Conectar.",
                           $"{t.Server} belongs to another game (seed {other}). The port probably changed: enter the new one in \"Server\" and press Connect."));
                    return;
                }
                if (t.Room == null && string.IsNullOrEmpty(t.Server))
                {
                    Fail(T("Falta el servidor: escríbelo en \"Servidor\" (host:puerto) y pulsa Conectar.", "No server yet: enter it in \"Server\" (host:port) and press Connect."));
                    return;
                }
                var why = t.Room != null
                    ? T("La sala no responde todavía. Sigo probando, también con el puerto nuevo si cambia.", "The room isn't answering yet. I'll keep trying, with the new port too if it changes.")
                    : T($"{t.Server} no responde. Sigo probando; si cambió el puerto, escríbelo en \"Servidor\" y pulsa Conectar.", $"{t.Server} isn't answering. I'll keep trying; if the port changed, enter it in \"Server\" and press Connect.");
                if (!waitTold) ClientLine(why, Theme.Warn, both: true);
                waitTold = true;
                Set(Status.Waiting, why);
            }
        }
        catch (Exception e)
        {
            if (mine == attempt) Fail(e.Message);
        }
    }

    static async Task<bool> Opened(Task opening) => await Task.WhenAny(opening, Task.Delay(90_000)) == opening && !opening.IsCanceled;

    // Asks the known address and the room's page at the same time, and only accepts a server that runs this seed:
    // archipelago.gg gives the old port of a sleeping room to somebody else's game.
    async Task<(string Found, string OtherSeed)> FindServer(ClientTarget t)
    {
        async Task<(string, string)> Try(Func<Task<string>> where)
        {
            try
            {
                var server = await where();
                if (string.IsNullOrWhiteSpace(server)) return (null, null);
                var seed = await Engine.GetServerSeedName(server);
                return t.SeedName == null || seed == t.SeedName ? (server, null) : (null, seed);
            }
            catch (Exception e) when (e is UserError or HttpRequestException or OperationCanceledException or JsonException or FormatException) { return (null, null); }
        }
        var tries = new List<Task<(string Found, string Other)>> { Task.Run(() => Try(() => Task.FromResult(t.Server))) };
        if (address != null && address != t.Server) tries.Add(Task.Run(() => Try(() => Task.FromResult(address))));
        if (t.Room != null && AskRoom != null) tries.Add(Task.Run(() => Try(() => AskRoom(t.Room))));
        string other = null;
        while (tries.Count > 0)
        {
            var done = await Task.WhenAny(tries);
            tries.Remove(done);
            var r = await done;
            if (r.Found != null) return (r.Found, null);
            other ??= r.Other;
        }
        return (null, other);
    }

    void Lost(string why)
    {
        if (Target == null || State is Status.Waiting or Status.Searching) return;
        if (!lossTold) ClientLine(T("Se perdió la conexión con el servidor. Reconectando...", "Lost the connection to the server. Reconnecting...") + (why.Length > 0 ? $" ({why})" : ""), Theme.Warn);
        lossTold = true;
        Set(Status.Waiting, T("Reconectando...", "Reconnecting..."));
        _ = Run(null, Target, ++attempt, waited: 1);
    }

    void OnExited(ApClient from, string error) => OnUi(() =>
    {
        if (from != client) return;
        client = null;
        clientFor = null;
        GameOpen = false;
        ready?.TrySetCanceled();
        if (error == null) { Target = null; attempt++; Set(Status.Off); return; }   // the user typed /exit
        var last = error.Split('\n').LastOrDefault(l => l.Trim().Length > 0) ?? "";
        ClientLine(error, Theme.Muted);
        Fail(error.Contains("NO_KH2_WORLD")
            ? T("Tu Archipelago no tiene el apworld de Kingdom Hearts 2.", "Your Archipelago doesn't have the Kingdom Hearts 2 apworld.")
            : T("El KH2 Client se cerró: ", "The KH2 Client closed: ") + last);
    });

    void OnReceived(ApClient from, JsonElement m) => OnUi(() => { if (from == client) Handle(m); });

    void Handle(JsonElement m)
    {
        string Str(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        int? Num(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        switch (Str("ev"))
        {
            case "ready":
                Version = Str("apworld");
                ClientLine($"Archipelago {Str("archipelago")}" + (Version.Length > 0 ? $"  ·  KH2 apworld {Version}" : ""), Theme.Muted);
                ready.TrySetResult();
                break;
            case "log":
                if (Str("level") != "debug") ClientLine(Str("text"));
                break;
            case "chat":
                Add(new LogEntry(LineSource.Client, m.GetProperty("parts").EnumerateArray().Select(PartOf).ToArray()));
                break;
            case "connected":
                lossTold = waitTold = false;
                Add(new LogEntry(LineSource.Launcher, new[] { (T($"✔ KH2 Client conectado como {Target?.Slot}.", $"✔ KH2 Client connected as {Target?.Slot}."), Theme.Ok) }));
                Set(Status.Connected);
                break;
            case "state":
                GameOpen = m.GetProperty("game").GetBoolean();
                if (m.GetProperty("server").GetBoolean() && Joined)
                {
                    HintPoints = Num("points"); HintCost = Num("cost");
                    Checked = Num("checked") ?? 0; Total = Num("total") ?? 0;
                }
                Changed?.Invoke();
                break;
            case "names":
                ItemNames = m.GetProperty("items").EnumerateArray().Select(x => x.GetString()).ToArray();
                LocationNames = m.GetProperty("locations").EnumerateArray().Select(x => x.GetString()).ToArray();
                break;
            case "hints":
                Hints = m.GetProperty("hints").EnumerateArray().Select(h => new ApHint(
                    h.GetProperty("item").GetString(), h.GetProperty("location").GetString(), h.GetProperty("receiver").GetString(),
                    h.GetProperty("finder").GetString(), h.GetProperty("entrance").GetString(), h.GetProperty("mine").GetBoolean(),
                    h.GetProperty("here").GetBoolean(), h.GetProperty("found").GetBoolean(), h.GetProperty("status").GetInt32())).ToList();
                HintsChanged?.Invoke();
                break;
            case "refused":
                Fail(Str("why") == "event_invalid_slot"
                    ? T($"El servidor no tiene ningún jugador llamado \"{Target?.Slot}\".", $"The server has no player named \"{Target?.Slot}\".")
                    : T($"\"{Target?.Slot}\" no juega Kingdom Hearts 2 en ese servidor.", $"\"{Target?.Slot}\" doesn't play Kingdom Hearts 2 on that server."));
                break;
            case "password":
                Fail(T("La sala pide contraseña.", "The room asks for a password."));
                PasswordNeeded?.Invoke();
                break;
            case "lost":
                Lost(Str("text"));
                break;
            case "closed":
                if (!m.GetProperty("intentional").GetBoolean()) Lost("");
                else if (Joined) Disconnect();   // the user typed /disconnect
                break;
        }
    }

    // Same meaning of the colors as in Archipelago's own client.
    static (string, Color) PartOf(JsonElement p)
    {
        var flags = p.GetProperty("f").GetInt32();
        var color = p.GetProperty("k").GetString() switch
        {
            "player_id" or "player_name" => p.GetProperty("own").GetBoolean() ? Color.FromArgb(238, 130, 238) : Color.FromArgb(250, 250, 210),
            "item_id" or "item_name" => (flags & 1) != 0 ? Color.FromArgb(185, 150, 255) : (flags & 2) != 0 ? Color.FromArgb(125, 150, 255)
                                      : (flags & 4) != 0 ? Color.FromArgb(250, 128, 114) : Color.FromArgb(90, 210, 225),
            "location_id" or "location_name" => Color.FromArgb(70, 215, 130),
            "entrance_name" => Color.FromArgb(120, 170, 255),
            _ => TextColor
        };
        return (p.GetProperty("t").GetString(), color);
    }

    // ------------------------------------------------------------- writing

    /// <summary>A message for the chat, or a command: ! for the server, / for the client.</summary>
    public void Say(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        if (client == null || State is Status.Starting)
        {
            ClientLine(T("Primero conecta el KH2 Client.", "Connect the KH2 Client first."), Theme.Warn);
            return;
        }
        if (text.StartsWith('/')) ClientLine("> " + text, Theme.Gold);   // the server repeats everything else
        else if (!Joined) { ClientLine(T("Todavía no hay conexión con el servidor.", "Not connected to the server yet."), Theme.Warn); return; }
        client.Say(text);
    }

    /// <summary>Asks for a hint: where an item is, or what a location has.</summary>
    public void Hint(string name)
    {
        var location = LocationNames.FirstOrDefault(l => l.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        var item = ItemNames.FirstOrDefault(i => i.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        Say(item == null && location != null ? "!hint_location " + location : "!hint " + (item ?? name.Trim()));
    }
}
