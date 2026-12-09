// FastSeed: cambia la seed de KH2 Archipelago sin rehacer el build completo del
// OpenKH Mods Manager.
//
// Como funciona:
//   El Mods Manager, en cada build, borra la carpeta "mod" y aplica TODOS los mods
//   (de menor a mayor prioridad). La seed siempre es el mod de mayor prioridad, asi
//   que se aplica la ultima. Eso significa que:
//       build completo con seed == build sin seed + aplicar la seed encima
//   FastSeed guarda una copia de los pocos archivos que toca la seed (en su version
//   "sin seed"), y al cambiar de seed restaura esos archivos y aplica la nueva seed
//   con el mismo parcheador de OpenKH (OpenKh.Patcher.dll de tu instalacion).

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;

namespace FastSeed;

public class UserError : Exception
{
    public UserError(string message) : base(message) { }
}

/// <summary>No se encontro la carpeta de OpenKH: la interfaz pide elegirla.</summary>
public sealed class OpenKhNotFound : UserError
{
    public OpenKhNotFound(string message) : base(message) { }
}

public static class Engine
{
    const string MapFileName = "patch-package-map.txt";
    const string MapSeparator = " $$$$ ";

    public static string KhRoot { get; private set; }      // carpeta donde va Seeds\ (la del .exe)
    public static string ToolRoot { get; private set; }    // carpeta donde va state\ (la del .exe)
    public static string OpenKhRoot { get; private set; }  // carpeta del OpenKH Mods Manager
    public static string AppsDir { get; private set; }
    public static string DataDir { get; private set; }     // extraccion del juego
    public static string ModDir { get; private set; }      // carpeta compilada que lee Panacea
    public static string StateDir { get; private set; }
    public static string SeedsDir { get; private set; }
    static string Language = "en";
    static string BaseDir;
    static bool _resolverInstalled;

    public static Action<string> Log = Console.WriteLine;

    // ------------------------------------------------------------------ rutas

    // ------------------------------------------------------------- idioma
    // Ingles por defecto; "lang=es" en state\ui-settings.txt (o --lang=es) lo pone en espanol.
    public static bool English = true;
    public static string T(string es, string en) => English ? en : es;

    static string SettingsFile => Path.Combine(StateDir, "ui-settings.txt");

    static string SavedSetting(string key)
    {
        if (!File.Exists(SettingsFile)) return null;
        var v = File.ReadLines(SettingsFile).FirstOrDefault(l => l.StartsWith(key + "="))?.Substring(key.Length + 1).Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    public static bool IsOpenKhFolder(string dir) =>
        dir != null && File.Exists(Path.Combine(dir, "OpenKh.Tools.ModsManager.exe"));

    /// <summary>Busca OpenKH cerca del .exe: la misma carpeta, una hermana "OpenKH", o la de arriba.</summary>
    static string FindOpenKh(string exeDir)
    {
        var parent = Path.GetDirectoryName(exeDir);
        var candidates = new List<string> { exeDir, Path.Combine(exeDir, "OpenKH") };
        if (parent != null)
        {
            candidates.Add(parent);
            candidates.Add(Path.Combine(parent, "OpenKH"));
            var grand = Path.GetDirectoryName(parent);
            if (grand != null) candidates.Add(Path.Combine(grand, "OpenKH"));
            try { candidates.AddRange(Directory.GetDirectories(parent).Where(d => Path.GetFileName(d).Contains("openkh", StringComparison.OrdinalIgnoreCase))); }
            catch { }
        }
        return candidates.Select(Path.GetFullPath).FirstOrDefault(IsOpenKhFolder);
    }

    /// <summary>Guarda la carpeta de OpenKH elegida (state\ui-settings.txt, clave openkh).</summary>
    public static void SaveOpenKhFolder(string dir)
    {
        var lines = File.Exists(SettingsFile) ? File.ReadAllLines(SettingsFile).Where(l => !l.StartsWith("openkh=")).ToList() : new List<string>();
        lines.Add("openkh=" + dir);
        File.WriteAllLines(SettingsFile, lines);
    }

    public static void Init(string[] args = null)
    {
        args ??= Array.Empty<string>();
        string Opt(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?.Substring(name.Length + 3);

        // Portable: todo vive junto al .exe (state\ y Seeds\). Compatibilidad con la instalacion
        // antigua <raiz>\FastSeed\bin\ (state en FastSeed\state, Seeds y OpenKH en <raiz>).
        var exeDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        var legacy = Path.GetFileName(exeDir).Equals("bin", StringComparison.OrdinalIgnoreCase) &&
                     Directory.Exists(Path.Combine(exeDir, "..", "state"));
        ToolRoot = legacy ? Path.GetFullPath(Path.Combine(exeDir, "..")) : exeDir;
        KhRoot = legacy ? Path.GetFullPath(Path.Combine(ToolRoot, "..")) : exeDir;
        StateDir = Opt("state") ?? Path.Combine(ToolRoot, "state");
        SeedsDir = Opt("seeds") ?? Path.Combine(KhRoot, "Seeds");
        BaseDir = Path.Combine(StateDir, "base");
        Directory.CreateDirectory(StateDir);
        Directory.CreateDirectory(SeedsDir);
        var lang = Opt("lang") ?? SavedSetting("lang");
        English = !string.Equals(lang, "es", StringComparison.OrdinalIgnoreCase);

        OpenKhRoot = Opt("openkh") ?? (SavedSetting("openkh") is { } saved && IsOpenKhFolder(saved) ? saved : null) ?? FindOpenKh(exeDir)
                     ?? throw new OpenKhNotFound(T(
                         "No encuentro OpenKH. Elige la carpeta donde está OpenKh.Tools.ModsManager.exe (o usa --openkh=<carpeta>).",
                         "Can't find OpenKH. Pick the folder that contains OpenKh.Tools.ModsManager.exe (or use --openkh=<folder>)."));
        AppsDir = Path.Combine(OpenKhRoot, "Apps");

        if (!_resolverInstalled)
        {
            _resolverInstalled = true;
            AssemblyLoadContext.Default.Resolving += (ctx, name) =>
            {
                var candidate = Path.Combine(AppsDir, name.Name + ".dll");
                return File.Exists(candidate) ? ctx.LoadFromAssemblyPath(candidate) : null;
            };
        }

        var cfgPath = Path.Combine(OpenKhRoot, "mods-manager.yml");
        if (!File.Exists(cfgPath))
            throw new UserError(T($"No encuentro {cfgPath}. Ejecuta primero el asistente del Mods Manager.", $"Can't find {cfgPath}. Run the Mods Manager setup wizard first."));
        var cfg = File.ReadAllLines(cfgPath)
            .Select(l => l.Split(':', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim())
            .ToDictionary(g => g.Key, g => g.First()[1].Trim());
        Config = cfg;

        DataDir = Opt("data") ?? CfgVal("extractedGameDataPath") ?? Path.Combine(OpenKhRoot, "data");
        // El Mods Manager compila en <compiledModPath>\<juego> (por defecto OpenKH\mod\kh2).
        ModDir = Opt("mod") ?? Path.Combine(CfgVal("compiledModPath") ?? Path.Combine(OpenKhRoot, "mod"), "kh2");
        Language = CfgVal("pcReleaseLanguage") ?? "en";
    }

    static Dictionary<string, string> Config = new();
    static string CfgVal(string key) => Config.TryGetValue(key, out var v) && v.Length > 0 && v != "''" && v != "\"\"" ? v.Trim('\'', '"') : null;

    // ------------------------------------------------------------- lanzar KH2

    static readonly string[] KhProcessNames = { "KINGDOM HEARTS II FINAL MIX", "KINGDOM HEARTS HD 1.5+2.5 Launcher", "KINGDOM HEARTS HD 1.5+2.5 ReMIX" };

    public static bool GameIsRunning() =>
        KhProcessNames.Any(n => System.Diagnostics.Process.GetProcessesByName(n).Length > 0);

    /// <summary>
    /// Abre KH2 igual que "Mod Loader -> Run Only" del Mods Manager (version PC), segun mods-manager.yml:
    ///  - Steam con "Steam API trick" (o sin Steam): abre KINGDOM HEARTS II FINAL MIX.exe directo.
    ///  - Steam normal: quick_launch=kh2 en panacea_settings.txt + steam://rungameid/2552430.
    ///  - Epic: quick_launch=kh2 + el link de Epic.
    /// </summary>
    public static void LaunchGame()
    {
        if (CfgVal("gameEdition") != "2")
            throw new UserError(T("El Mods Manager no está configurado para la versión de PC; ábrelo desde ahí.", "The Mods Manager isn't set up for the PC version; launch the game from there."));
        var gameDir = CfgVal("pcReleaseLocation");
        if (gameDir == null || !Directory.Exists(gameDir))
            throw new UserError(T("No encuentro la carpeta del juego (pcReleaseLocation). Revisa el asistente del Mods Manager.", "Can't find the game folder (pcReleaseLocation). Check the Mods Manager setup wizard."));
        if (GameIsRunning())
            throw new UserError(T("KH2 ya está abierto.", "KH2 is already running."));

        var seeds = EnabledSeedsInManager();
        if (seeds.Count > 0)
            throw new UserError(T("El Mods Manager tiene una seed en la lista (", "The Mods Manager has a seed in its mod list (") + string.Join(", ", seeds) + T("). Quítala y haz Build antes de jugar.", "). Remove it and Build before playing."));
        if (!File.Exists(Path.Combine(ModDir, MapFileName)))
            throw new UserError(T("No hay build de mods. Haz un Build en el Mods Manager (sin seed).", "There's no mod build. Do a Build in the Mods Manager (without a seed)."));

        var panacea = CfgVal("panaceaInstalled") == "true";
        var settings = Path.Combine(gameDir, "panacea_settings.txt");
        if (panacea && !File.Exists(settings))
            File.WriteAllLines(settings, new[] { "mod_path=" + Path.GetFullPath(Path.Combine(ModDir, "..")), "show_console=False" });

        var version = CfgVal("pcVersion") ?? "Steam";
        var trick = CfgVal("steamAPITrick1525") == "true";
        if ((version == "Steam" && !trick) || version == "EGS")
        {
            if (panacea)
            {
                // El Mods Manager agrega la linea cada vez; aqui se reemplaza para no acumularla.
                var lines = File.ReadAllLines(settings).Where(l => !l.StartsWith("quick_launch=")).ToList();
                lines.Add("quick_launch=kh2");
                File.WriteAllLines(settings, lines);
            }
            var url = version == "EGS"
                ? "com.epicgames.launcher://apps/4158b699dd70447a981fee752d970a3e%3A5aac304f0e8948268ddfd404334dbdc7%3A68c214c58f694ae88c2dab6f209b43e4?action=launch&silent=true"
                : "steam://rungameid/2552430";
            Log(T("Abriendo KH2 con ", "Launching KH2 through ") + (version == "EGS" ? "Epic" : "Steam") + "...");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        else
        {
            var exe = Path.Combine(gameDir, "KINGDOM HEARTS II FINAL MIX.exe");
            if (!File.Exists(exe))
                throw new UserError(T("No encuentro ", "Can't find ") + exe);
            Log(T("Abriendo KH2...", "Launching KH2..."));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { WorkingDirectory = gameDir, UseShellExecute = false });
        }
    }

    static void RequireBuild()
    {
        if (!File.Exists(Path.Combine(ModDir, MapFileName)))
            throw new UserError(
                $"No hay un build en {ModDir}.\n" +
                "Primero haz un build completo SIN seed en el Mods Manager (Mod Loader -> Build Only).");
    }

    // ------------------------------------------------------------- base / sello

    // El Mods Manager reescribe patch-package-map.txt en cada build. Guardamos su
    // hash y fecha despues de cada operacion nuestra; si no coinciden, hubo un build
    // nuevo en el Mods Manager y la "base" guardada ya no sirve.
    static string CurrentStamp()
    {
        var map = Path.Combine(ModDir, MapFileName);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(map)));
        return hash + "|" + File.GetLastWriteTimeUtc(map).Ticks;
    }

    static void SaveStamp() => File.WriteAllText(Path.Combine(StateDir, "stamp.txt"), CurrentStamp());

    static bool BaseIsValid()
    {
        var stampFile = Path.Combine(StateDir, "stamp.txt");
        return File.Exists(stampFile) && File.Exists(Path.Combine(ModDir, MapFileName))
            && File.ReadAllText(stampFile) == CurrentStamp();
    }

    static void EnsureBase()
    {
        RequireBuild();
        if (BaseIsValid())
            return;

        Log(T("Detecté un build nuevo del Mods Manager: lo tomo como base (sin seed).", "Found a new Mods Manager build: using it as the base (no seed)."));
        var seeds = EnabledSeedsInManager();
        if (seeds.Count > 0)
            throw new UserError(
                T("El Mods Manager tiene una seed activada en la lista:\n  - ", "The Mods Manager has a seed enabled in its list:\n  - ") + string.Join("\n  - ", seeds) + "\n" +
                T("Con FastSeed las seeds NO van en el Mods Manager. Quítala de la lista (o usa \"Arreglar mods\"),\nhaz un build completo (Mod Loader -> Build Only) y vuelve a intentarlo.",
                  "With FastSeed, seeds do NOT go in the Mods Manager. Remove it from the list (or use \"Fix mods\"),\ndo a full build (Mod Loader -> Build Only) and try again."));

        if (Directory.Exists(BaseDir))
            Directory.Delete(BaseDir, true);
        Directory.CreateDirectory(BaseDir);
        File.Copy(Path.Combine(ModDir, MapFileName), Path.Combine(StateDir, "basemap.txt"), true);
        File.WriteAllText(Path.Combine(StateDir, "absent.txt"), "");
        File.WriteAllText(Path.Combine(StateDir, "applied.txt"), "");
        File.Delete(Path.Combine(StateDir, "current.txt"));
        // Lista de mods con la que se hizo ese build, para avisar si despues cambia sin Build.
        var modList = Path.Combine(OpenKhRoot, "mods-KH2.txt");
        if (File.Exists(modList))
            File.Copy(modList, Path.Combine(StateDir, "buildmods.txt"), true);
        SaveStamp();
    }

    // ------------------------------------------------------- revisar instalacion

    public enum CheckLevel { Ok, Warn, Error, Info }   // Info = opcional que no esta (se muestra en gris)
    public record SetupCheck(CheckLevel Level, string Text);

    record ModInfo(string Name, string Title, int Order);   // Order: 0 = prioridad mas alta; -1 = no activado

    static List<string> EnabledMods()
    {
        var list = Path.Combine(OpenKhRoot, "mods-KH2.txt");
        return File.Exists(list) ? File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).ToList() : new();
    }

    static List<ModInfo> InstalledMods()
    {
        var root = ModsRoot;
        var enabled = EnabledMods();
        var result = new List<ModInfo>();
        if (!Directory.Exists(root)) return result;
        foreach (var yml in Directory.EnumerateFiles(root, "mod.yml", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2 }))
        {
            var name = Path.GetRelativePath(root, Path.GetDirectoryName(yml)).Replace('\\', '/');
            var title = File.ReadLines(yml).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("title:"))?.Substring(6).Trim().Trim('"', '\'') ?? name;
            result.Add(new ModInfo(name, title, enabled.FindIndex(e => e.Equals(name, StringComparison.OrdinalIgnoreCase))));
        }
        return result;
    }

    // ------------------------------------------------ arreglar / instalar mods

    /// <summary>Carpeta de mods instalados de KH2 (installedModsPath del Mods Manager o OpenKH\mods).</summary>
    public static string ModsRoot =>
        Path.Combine(CfgVal("installedModsPath") ?? Path.Combine(OpenKhRoot, "mods"), "kh2");

    public record KnownMod(string Repo, string Label, bool Required, string Why);

    /// <summary>Mods de la guia de KH2 de Archipelago, en el orden que deben quedar en la lista.</summary>
    public static KnownMod[] ApMods => new[]
    {
        new KnownMod("JaredWeakStrike/APCompanion", "Archipelago Companion", true, ""),
        new KnownMod("TopazTK/KH2-ArchipelagoEnablers", "KH2 Archipelago Enablers", false, T("DeathLink y autoguardado", "DeathLink and autosave")),
        new KnownMod("JaredWeakStrike/AP_QOL", "Archipelago Companion QOL", false, T("mejoras de calidad de vida", "quality-of-life tweaks")),
        new KnownMod("KH2FM-Mods-Num/GoA-ROM-Edition", "GoA ROM Edition", true, ""),
    };

    /// <summary>Encuentra cada mod de ApMods entre los instalados (por carpeta o por titulo).</summary>
    static Dictionary<string, ModInfo> LocateApMods(List<ModInfo> mods)
    {
        ModInfo Find(Func<ModInfo, bool> match) =>
            mods.Where(match).OrderBy(m => m.Order < 0 ? int.MaxValue : m.Order).FirstOrDefault();
        bool TitleIs(ModInfo m, string start) => m.Title.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        bool N(ModInfo m, string name) => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["KH2FM-Mods-Num/GoA-ROM-Edition"] = Find(m => N(m, "KH2FM-Mods-Num/GoA-ROM-Edition") || TitleIs(m, "GoA ROM Edition")),
            ["JaredWeakStrike/APCompanion"] = Find(m => N(m, "JaredWeakStrike/APCompanion") || m.Title.Equals("Archipelago Companion", StringComparison.OrdinalIgnoreCase)),
            ["TopazTK/KH2-ArchipelagoEnablers"] = Find(m => m.Name.StartsWith("TopazTK/KH2-ArchipelagoEnablers", StringComparison.OrdinalIgnoreCase) || TitleIs(m, "KH2 - Archipelago Enablers")),
            ["JaredWeakStrike/AP_QOL"] = Find(m => N(m, "JaredWeakStrike/AP_QOL") || m.Title.Equals("Archipelago Companion QOL", StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>Estado de cada mod de Archipelago: null = no instalado, -1 = desactivado, n = posicion.</summary>
    public static List<(KnownMod Mod, int? Order)> ApModStatus()
    {
        var found = LocateApMods(InstalledMods());
        return ApMods.Select(k => (k, found[k.Repo] is { } m ? (int?)m.Order : null)).ToList();
    }

    public static bool ModsManagerRunning() =>
        System.Diagnostics.Process.GetProcessesByName("OpenKh.Tools.ModsManager").Length > 0;

    /// <summary>
    /// Calcula la lista de mods arreglada (sin tocar el disco). Solo cambia lo necesario:
    /// activa los obligatorios (y los de <paramref name="enable"/>), saca seeds de la lista,
    /// desactiva auto-save/soft-reset si choca con Enablers, y deja GoA ROM al final
    /// (asi todos los mods de Archipelago quedan por encima).
    /// </summary>
    public static (List<string> List, List<string> Changes) PlanModFixes(IEnumerable<string> enable = null)
    {
        var mods = InstalledMods();
        var ap = LocateApMods(mods);
        var list = EnabledMods();
        var changes = new List<string>();
        var want = new HashSet<string>(enable ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);

        foreach (var s in EnabledSeedsInManager())
        {
            list.RemoveAll(l => l.Equals(s, StringComparison.OrdinalIgnoreCase));
            changes.Add(T($"Sacar la seed {s} de la lista (con FastSeed no va ahí).", $"Remove seed {s} from the list (with FastSeed it doesn't go there)."));
        }

        // Activar (o agregar recien instalados) en el orden de ApMods, justo despues del anterior de Archipelago.
        foreach (var k in ApMods)
        {
            var name = ap[k.Repo]?.Name ?? (want.Contains(k.Repo) && Directory.Exists(Path.Combine(ModsRoot, k.Repo)) ? k.Repo : null);
            if (name == null || list.Any(l => l.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (!k.Required && !want.Contains(k.Repo)) continue;
            var prev = ApMods.TakeWhile(x => x != k).Select(x => ap[x.Repo]?.Name ?? x.Repo)
                .Select(n => list.FindIndex(l => l.Equals(n, StringComparison.OrdinalIgnoreCase))).DefaultIfEmpty(-1).Max();
            list.Insert(prev + 1, name);
            changes.Add(T($"Activar {k.Label}.", $"Enable {k.Label}."));
        }

        var enab = ap["TopazTK/KH2-ArchipelagoEnablers"]?.Name ?? (list.Contains("TopazTK/KH2-ArchipelagoEnablers") ? "TopazTK/KH2-ArchipelagoEnablers" : null);
        var lite = enab != null && enab.Contains("LITE", StringComparison.OrdinalIgnoreCase);
        if (enab != null && !lite && list.Any(l => l.Equals(enab, StringComparison.OrdinalIgnoreCase)))
            foreach (var c in list.Where(l => l.Contains("auto-save", StringComparison.OrdinalIgnoreCase) || l.Contains("soft-reset", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                list.Remove(c);
                changes.Add(T($"Desactivar {c} (choca con KH2 Archipelago Enablers).", $"Disable {c} (conflicts with KH2 Archipelago Enablers)."));
            }

        var goa = ap["KH2FM-Mods-Num/GoA-ROM-Edition"]?.Name;
        var gi = goa == null ? -1 : list.FindIndex(l => l.Equals(goa, StringComparison.OrdinalIgnoreCase));
        if (gi >= 0 && gi != list.Count - 1)
        {
            list.RemoveAt(gi);
            list.Add(goa);
            changes.Add(T("Mover GoA ROM Edition al final de la lista (prioridad más baja).", "Move GoA ROM Edition to the bottom of the list (lowest priority)."));
        }
        return (list, changes);
    }

    /// <summary>Escribe la lista de mods (con copia de seguridad en state\mods-KH2.backup.txt).</summary>
    public static void SaveModList(List<string> list)
    {
        if (ModsManagerRunning())
            throw new UserError(T("Cierra el Mods Manager primero (si está abierto, vuelve a escribir su lista al cerrarse).",
                                  "Close the Mods Manager first (if it's open, it writes its own list back when it closes)."));
        var file = Path.Combine(OpenKhRoot, "mods-KH2.txt");
        if (File.Exists(file))
            File.Copy(file, Path.Combine(StateDir, "mods-KH2.backup.txt"), true);
        File.WriteAllLines(file, list);
        Log(T("Lista de mods guardada (copia de la anterior en state\\mods-KH2.backup.txt).", "Mod list saved (previous one backed up to state\\mods-KH2.backup.txt)."));
    }

    /// <summary>Instala un mod de GitHub igual que el Mods Manager (git clone en mods\kh2\autor\repo).</summary>
    public static void InstallMod(string repo)
    {
        var dst = Path.Combine(ModsRoot, repo.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(Path.Combine(dst, "mod.yml")))
        {
            Log(T($"{repo} ya está instalado.", $"{repo} is already installed."));
            return;
        }
        if (Directory.Exists(dst) && Directory.EnumerateFileSystemEntries(dst).Any())
            throw new UserError(T($"La carpeta {dst} ya existe pero no tiene mod.yml. Bórrala o instala el mod desde el Mods Manager.",
                                  $"Folder {dst} exists but has no mod.yml. Delete it or install the mod from the Mods Manager."));
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        Log(T($"Descargando {repo} de GitHub...", $"Downloading {repo} from GitHub..."));

        var git = FindGit();
        if (git != null)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(git)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
            };
            foreach (var a in new[] { "clone", "--recurse-submodules", RepoUrl(repo), dst }) psi.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(psi);
            var err = p.StandardError.ReadToEndAsync();
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                try { if (Directory.Exists(dst)) Directory.Delete(dst, true); } catch { }
                throw new UserError(T($"No se pudo descargar {repo}:\n", $"Couldn't download {repo}:\n") + err.Result.Trim());
            }
        }
        else
        {
            // Sin git: el .zip de la rama principal (el Mods Manager no podra actualizarlo, pero funciona igual).
            using var http = new System.Net.Http.HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FastSeed/1.0");
            var bytes = http.GetByteArrayAsync($"https://api.github.com/repos/{repo}/zipball").GetAwaiter().GetResult();
            var tmp = dst + ".tmp";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            using (var ms = new MemoryStream(bytes))
            using (var za = new System.IO.Compression.ZipArchive(ms))
                za.ExtractToDirectory(tmp);
            Directory.Move(Directory.GetDirectories(tmp).Single(), dst);
            Directory.Delete(tmp, true);
            Log(T("(Sin git instalado: el Mods Manager no podrá actualizar este mod solo.)", "(Git isn't installed: the Mods Manager won't be able to update this mod by itself.)"));
        }
        if (!File.Exists(Path.Combine(dst, "mod.yml")))
            throw new UserError(T($"{repo} se descargó pero no tiene mod.yml.", $"{repo} downloaded but has no mod.yml."));
        Log(T($"{repo} instalado.", $"{repo} installed."));
    }

    // Enablers vive en codeberg (lo que instala el Mods Manager); el resto en GitHub.
    static string RepoUrl(string repo) =>
        repo.StartsWith("TopazTK/KH2-ArchipelagoEnablers", StringComparison.OrdinalIgnoreCase)
            ? $"https://codeberg.org/{repo}" : $"https://github.com/{repo}";

    static string FindGit()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try { var g = Path.Combine(dir.Trim(), "git.exe"); if (File.Exists(g)) return g; } catch { }
        }
        var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        return File.Exists(pf) ? pf : null;
    }

    /// <summary>
    /// Revisa lo que pide la guia de KH2 de Archipelago: mods obligatorios instalados y activados,
    /// Archipelago Companion por encima de GoA ROM, conflictos, Panacea/LuaBackend, scripts viejos
    /// de GoA y si la lista de mods cambio despues del ultimo Build.
    /// </summary>
    public static List<SetupCheck> CheckSetup()
    {
        var r = new List<SetupCheck>();
        void Ok(string t) => r.Add(new(CheckLevel.Ok, t));
        void Warn(string t) => r.Add(new(CheckLevel.Warn, t));
        void Err(string t) => r.Add(new(CheckLevel.Error, t));

        var mods = InstalledMods();
        var ap = LocateApMods(mods);
        var goa = ap["KH2FM-Mods-Num/GoA-ROM-Edition"];
        var comp = ap["JaredWeakStrike/APCompanion"];
        var enab = ap["TopazTK/KH2-ArchipelagoEnablers"];
        var qol = ap["JaredWeakStrike/AP_QOL"];

        void Required(ModInfo m, string label, string repo)
        {
            if (m == null) Err(T($"Falta el mod {label} ({repo}). Usa \"Instalar mods\".", $"Missing mod {label} ({repo}). Use \"Install mods\"."));
            else if (m.Order < 0) Err(T($"{label} está instalado pero NO activado. Usa \"Arreglar mods\".", $"{label} is installed but NOT enabled. Use \"Fix mods\"."));
            else Ok(T($"{label} activado (posición {m.Order + 1}).", $"{label} enabled (position {m.Order + 1})."));
        }
        Required(goa, "GoA ROM Edition", "KH2FM-Mods-Num/GoA-ROM-Edition");
        Required(comp, "Archipelago Companion", "JaredWeakStrike/APCompanion");

        // Opcionales: solo una linea de estado (gris si no estan) y su prioridad si estan activados.
        void Optional(ModInfo m, string label, string repo, string why)
        {
            if (m == null) r.Add(new(CheckLevel.Info, T($"Opcional: {label} no está instalado ({repo}){why}.", $"Optional: {label} is not installed ({repo}){why}.")));
            else if (m.Order < 0) r.Add(new(CheckLevel.Info, T($"Opcional: {label} está instalado pero desactivado{why}.", $"Optional: {label} is installed but disabled{why}.")));
            else Ok(T($"Opcional: {label} activado (posición {m.Order + 1}).", $"Optional: {label} enabled (position {m.Order + 1})."));
        }
        Optional(enab, "KH2 Archipelago Enablers", "TopazTK/KH2-ArchipelagoEnablers", T(" — da DeathLink y autoguardado", " — adds DeathLink and autosave"));
        Optional(qol, "Archipelago Companion QOL", "JaredWeakStrike/AP_QOL", "");

        // Orden: mas arriba en la lista = mas prioridad. La guia exige Companion por encima de GoA ROM.
        if (goa?.Order >= 0)
        {
            var orderOk = true;
            if (comp?.Order >= 0 && comp.Order > goa.Order)
            {
                orderOk = false;
                Err(T("Archipelago Companion tiene que estar ARRIBA de GoA ROM Edition (si no, la vida/magia sube sin parar).", "Archipelago Companion must be ABOVE GoA ROM Edition (otherwise HP/MP keep going up)."));
            }
            foreach (var (m, label) in new[] { (enab, "KH2 Archipelago Enablers"), (qol, "Archipelago Companion QOL") })
                if (m?.Order >= 0 && m.Order > goa.Order)
                {
                    orderOk = false;
                    Warn(T($"{label} debería estar ARRIBA de GoA ROM Edition.", $"{label} should be ABOVE GoA ROM Edition."));
                }
            var below = mods.Where(m => m.Order > goa.Order).OrderBy(m => m.Order).Select(m => m.Title).ToList();
            if (below.Count > 0)
                Warn(T("Recomendado: GoA ROM Edition al final de la lista. Debajo tiene: ", "Recommended: GoA ROM Edition at the bottom of the list. Below it: ") + string.Join(", ", below));
            if (orderOk && comp?.Order >= 0)
                Ok(T("Orden de prioridad correcto: los mods de Archipelago están arriba de GoA ROM.", "Priority order is correct: the Archipelago mods are above GoA ROM."));
        }

        // Conflictos que nombra la guia.
        var lite = enab != null && enab.Name.Contains("LITE", StringComparison.OrdinalIgnoreCase) | enab.Title.Contains("LITE", StringComparison.OrdinalIgnoreCase);
        foreach (var c in mods.Where(m => m.Order >= 0 && (m.Name.Contains("auto-save", StringComparison.OrdinalIgnoreCase) || m.Name.Contains("soft-reset", StringComparison.OrdinalIgnoreCase))))
            if (enab?.Order >= 0 && !lite)
                Err(T($"{c.Title} choca con KH2 Archipelago Enablers. Quita uno, o usa TopazTK/KH2-ArchipelagoEnablersLITE.", $"{c.Title} conflicts with KH2 Archipelago Enablers. Remove one, or use TopazTK/KH2-ArchipelagoEnablersLITE."));

        var seeds = EnabledSeedsInManager();
        if (seeds.Count > 0)
            Err(T("Hay una seed activada en el Mods Manager (", "There's a seed enabled in the Mods Manager (") + string.Join(", ", seeds) + T("). Con FastSeed no va ahí: quítala y haz Build.", "). With FastSeed it doesn't go there: remove it and Build."));

        // Build al dia con la lista de mods.
        var map = Path.Combine(ModDir, MapFileName);
        var buildMods = Path.Combine(StateDir, "buildmods.txt");
        if (!File.Exists(map))
            Err(T("No hay build de mods. Haz Mod Loader → Build Only en el Mods Manager.", "There's no mod build. Do Mod Loader → Build Only in the Mods Manager."));
        else if (BaseIsValid() && File.Exists(buildMods))
        {
            if (!File.ReadAllLines(buildMods).Select(l => l.Trim()).Where(l => l.Length > 0).SequenceEqual(EnabledMods()))
                Warn(T("Cambiaste la lista de mods después del último Build: haz Build Only en el Mods Manager (sin seed).", "You changed the mod list after the last Build: do Build Only in the Mods Manager (without a seed)."));
            else Ok(T("El build está al día con tu lista de mods.", "The build is up to date with your mod list."));
        }
        else if (File.Exists(Path.Combine(OpenKhRoot, "mods-KH2.txt")) &&
                 File.GetLastWriteTimeUtc(Path.Combine(OpenKhRoot, "mods-KH2.txt")) > File.GetLastWriteTimeUtc(map).AddSeconds(5))
            Warn(T("La lista de mods cambió después del último Build: haz Build Only en el Mods Manager (sin seed).", "The mod list changed after the last Build: do Build Only in the Mods Manager (without a seed)."));

        // Panacea y LuaBackend en la carpeta del juego.
        var gameDir = CfgVal("pcReleaseLocation");
        if (gameDir != null && Directory.Exists(gameDir))
        {
            if (File.Exists(Path.Combine(gameDir, "DBGHELP.dll")) || File.Exists(Path.Combine(gameDir, "version.dll")))
            {
                var ps = Path.Combine(gameDir, "panacea_settings.txt");
                var modPath = File.Exists(ps) ? File.ReadLines(ps).FirstOrDefault(l => l.StartsWith("mod_path="))?.Substring(9).Trim() : null;
                var expected = Path.GetFullPath(Path.Combine(ModDir, ".."));
                if (modPath != null && Path.GetFullPath(modPath).TrimEnd('\\') .Equals(expected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    Ok(T("Panacea instalado y apuntando a tus mods.", "Panacea is installed and pointing to your mods."));
                else
                    Err(T($"Panacea no apunta a tus mods (mod_path={modPath ?? "?"}, debería ser {expected}). Reinstala Panacea desde el asistente del Mods Manager.", $"Panacea doesn't point to your mods (mod_path={modPath ?? "?"}, should be {expected}). Reinstall Panacea from the Mods Manager setup wizard."));
            }
            else Err(T("Panacea no está instalado en la carpeta del juego. Instálalo desde el asistente del Mods Manager.", "Panacea isn't installed in the game folder. Install it from the Mods Manager setup wizard."));

            var toml = Path.Combine(gameDir, "LuaBackend.toml");
            if (!File.Exists(Path.Combine(gameDir, "LuaBackend.dll")) || !File.Exists(toml))
                Err(T("LuaBackend no está instalado. Instálalo desde el asistente del Mods Manager.", "LuaBackend isn't installed. Install it from the Mods Manager setup wizard."));
            else if (!File.ReadAllText(toml).Replace('\\', '/').Contains(Path.Combine(ModDir, "scripts").Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                Err(T("LuaBackend no carga los scripts de tus mods (falta ", "LuaBackend doesn't load your mods' scripts (") + Path.Combine(ModDir, "scripts") + T(" en LuaBackend.toml). Configúralo desde el asistente del Mods Manager.", " is missing from LuaBackend.toml). Set it up from the Mods Manager setup wizard."));
            else Ok(T("LuaBackend instalado y configurado.", "LuaBackend is installed and configured."));
        }
        else Err(T("No encuentro la carpeta del juego. Revisa el asistente del Mods Manager.", "Can't find the game folder. Check the Mods Manager setup wizard."));

        // Script viejo de GoA en Documentos (error comun segun la guia).
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        foreach (var dir in new[] { Path.Combine(docs, "KINGDOM HEARTS HD 1.5+2.5 ReMIX", "scripts", "kh2"),
                                    Path.Combine(docs, "My Games", "KINGDOM HEARTS HD 1.5+2.5 ReMIX", "scripts", "kh2") })
            if (Directory.Exists(dir))
                foreach (var lua in Directory.EnumerateFiles(dir, "*.lua").Where(f => Path.GetFileName(f).Contains("goa", StringComparison.OrdinalIgnoreCase)))
                    Err(T($"Script viejo de GoA en {lua}. Bórralo: choca con Archipelago Companion.", $"Old GoA script in {lua}. Delete it: it conflicts with Archipelago Companion."));

        return r;
    }

    // Las seeds que genera Archipelago para KH2 se titulan "Archipelago Seed - <slot>".
    public static List<string> EnabledSeedsInManager()
    {
        var result = new List<string>();
        var list = Path.Combine(OpenKhRoot, "mods-KH2.txt");
        if (!File.Exists(list))
            return result;
        foreach (var name in File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var yml = Path.Combine(ModsRoot, name, "mod.yml");
            if (File.Exists(yml) && File.ReadLines(yml).Any(l => l.TrimStart().StartsWith("title: Archipelago Seed", StringComparison.OrdinalIgnoreCase)))
                result.Add(name);
        }
        return result;
    }

    // ------------------------------------------------------------- restaurar

    static List<string> ReadList(string file) =>
        File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 0).ToList() : new List<string>();

    static void RestoreApplied()
    {
        var applied = ReadList(Path.Combine(StateDir, "applied.txt"));
        var absent = new HashSet<string>(ReadList(Path.Combine(StateDir, "absent.txt")), StringComparer.OrdinalIgnoreCase);
        foreach (var name in applied)
        {
            var dst = Path.Combine(ModDir, name);
            var saved = Path.Combine(BaseDir, name);
            if (File.Exists(saved))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(saved, dst, true);
            }
            else if (absent.Contains(name) && File.Exists(dst))
            {
                File.Delete(dst);
            }
        }
        File.WriteAllText(Path.Combine(StateDir, "applied.txt"), "");
    }

    /// <summary>Quita la seed aplicada: la carpeta mod queda igual que el ultimo build sin seed.</summary>
    public static void Remove()
    {
        EnsureBase();
        RestoreApplied();
        File.Copy(Path.Combine(StateDir, "basemap.txt"), Path.Combine(ModDir, MapFileName), true);
        File.Delete(Path.Combine(StateDir, "current.txt"));
        SaveStamp();
        Log(T("Seed quitada. El juego queda sin seed (igual que el último build del Mods Manager).", "Seed removed. The game is back to no seed (same as the last Mods Manager build)."));
    }

    // ------------------------------------------------------------------ apply

    /// <summary>
    /// Aplica una seed: el .zip de KH2 de un jugador, el AP_xxxx.zip completo de la
    /// generacion (se elige el jugador por <paramref name="slot"/>) o una carpeta con mod.yml.
    /// </summary>
    public static SeedInfo Apply(string seedArg, string slot = null)
    {
        var seedPath = Path.GetFullPath(seedArg.Trim('"'));
        string seedDir;
        if (File.Exists(seedPath) && seedPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            bool isPlayerZip;
            using (var za = ZipFile.OpenRead(seedPath))
                isPlayerZip = za.Entries.Any(e => e.Name.Equals("mod.yml", StringComparison.OrdinalIgnoreCase));
            if (!isPlayerZip)
                seedPath = ExtractPlayerZip(seedPath, slot);

            seedDir = Path.Combine(StateDir, "seed");
            if (Directory.Exists(seedDir))
                Directory.Delete(seedDir, true);
            ZipFile.ExtractToDirectory(seedPath, seedDir);
        }
        else if (Directory.Exists(seedPath))
        {
            seedDir = seedPath;
        }
        else
        {
            throw new UserError(T($"No encuentro la seed: {seedPath}", $"Can't find the seed: {seedPath}"));
        }

        var ymlPath = Directory.EnumerateFiles(seedDir, "mod.yml", SearchOption.AllDirectories)
            .OrderBy(p => p.Length).FirstOrDefault()
            ?? throw new UserError(T("Ese archivo no tiene mod.yml. ¿Es el .zip de KH2 que da la sala de Archipelago?",
                                     "That file has no mod.yml. Is it the KH2 .zip from the Archipelago room?"));
        var modBase = Path.GetDirectoryName(ymlPath);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        EnsureBase();

        Log(T("Restaurando archivos de la seed anterior...", "Restoring the previous seed's files..."));
        RestoreApplied();

        var info = PatchSeed(ymlPath, modBase);
        if (File.Exists(seedPath))
            info = PeekSeed(seedPath) ?? info;
        info = info with { FileName = Path.GetFileName(seedPath) };

        File.WriteAllLines(Path.Combine(StateDir, "current.txt"), new[] { info.FileName, info.SeedName ?? "", info.Slot ?? "" });
        SaveStamp();
        Log(T($"Listo en {sw.Elapsed.TotalSeconds:0.0} s. Seed aplicada: {info.FileName}", $"Done in {sw.Elapsed.TotalSeconds:0.0} s. Seed applied: {info.FileName}"));
        if (info.Server != null)
        {
            Log(T("El archivo trae el servidor: ", "The file includes the server: ") + info.Server);
            RememberServer(info.FileName, info.Server);
        }
        Log(T("Abre el juego con ▶ Jugar KH2 (o Mods Manager -> Mod Loader -> Run Only, NO Build).", "Start the game with ▶ Play KH2 (or Mods Manager -> Mod Loader -> Run Only, NOT Build)."));
        return info;
    }

    public record SeedInfo(string SeedName, string Slot, string FileName, string Server = null);

    /// <summary>
    /// Lee los datos de una seed de KH2 dentro de un zip (mod.yml + archipelago.json).
    /// archipelago.json trae el nombre exacto del jugador y, si el zip se bajo de un sitio
    /// (archipelago.gg, lobby de Ionium...), el servidor "host:puerto". Null si no es una seed de KH2.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static SeedInfo ReadZipInfo(ZipArchive za, string file)
    {
        var yml = za.Entries.FirstOrDefault(e => e.Name.Equals("mod.yml", StringComparison.OrdinalIgnoreCase));
        if (yml == null) return null;
        OpenKh.Patcher.Metadata md;
        using (var ys = yml.Open()) md = OpenKh.Patcher.Metadata.Read(ys);
        if (SlotFromTitle(md.Title) == null) return null;
        var info = InfoFrom(md.Title, md.Description, file);

        var manifest = za.Entries.FirstOrDefault(e => e.Name.Equals("archipelago.json", StringComparison.OrdinalIgnoreCase));
        if (manifest != null)
        {
            try
            {
                using var ms = manifest.Open();
                using var doc = System.Text.Json.JsonDocument.Parse(ms);
                string Str(string k) => doc.RootElement.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String && v.GetString().Length > 0 ? v.GetString() : null;
                info = info with { Slot = Str("player_name") ?? info.Slot, Server = Str("server") };
            }
            catch (System.Text.Json.JsonException) { }
        }
        return info;
    }

    /// <summary>Datos de una seed en un .zip sin instalarla (null si no es una seed de KH2 de un jugador).</summary>
    public static SeedInfo PeekSeed(string zipPath)
    {
        try
        {
            using var za = ZipFile.OpenRead(zipPath);
            return ReadZipInfo(za, Path.GetFileName(zipPath));
        }
        catch (InvalidDataException) { return null; }
    }

    // --------------------------------------------------------- seeds guardadas

    /// <summary>Un .zip de la carpeta Seeds: la seed de un jugador o el AP_xxxx.zip completo (Slots = jugadores de KH2).</summary>
    public record SavedSeed(string Path, SeedInfo Info, DateTime Date, List<string> Slots)
    {
        public bool IsFull => Slots != null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<SavedSeed> ListSavedSeeds()
    {
        var result = new List<SavedSeed>();
        if (!Directory.Exists(SeedsDir)) return result;
        var servers = LoadServers();
        foreach (var file in Directory.EnumerateFiles(SeedsDir, "*.zip"))
        {
            try
            {
                using var za = ZipFile.OpenRead(file);
                var info = ReadZipInfo(za, System.IO.Path.GetFileName(file));
                List<string> slots = null;
                if (info == null)
                {
                    // AP_xxxx.zip completo: mirar que jugadores de KH2 trae
                    slots = new();
                    string seedName = null;
                    foreach (var e in za.Entries.Where(e => e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
                    {
                        using var ms = new MemoryStream();
                        using (var es = e.Open()) es.CopyTo(ms);
                        ms.Position = 0;
                        try
                        {
                            using var inner = new ZipArchive(ms, ZipArchiveMode.Read);
                            var i = ReadZipInfo(inner, e.Name);
                            if (i != null) { slots.Add(i.Slot); seedName ??= i.SeedName; }
                        }
                        catch (InvalidDataException) { }
                    }
                    if (slots.Count == 0) continue;
                    info = new SeedInfo(seedName, null, System.IO.Path.GetFileName(file));
                }
                if (servers.TryGetValue(System.IO.Path.GetFileName(file), out var srv))
                    info = info with { Server = srv };
                result.Add(new SavedSeed(file, info, File.GetLastWriteTime(file), slots));
            }
            catch (InvalidDataException) { }
            catch (IOException) { }
        }
        return result.OrderByDescending(s => s.Date).ToList();
    }

    // Servidor recordado por cada seed (state\servers.txt: archivo|host:puerto).
    static Dictionary<string, string> LoadServers()
    {
        var f = Path.Combine(StateDir, "servers.txt");
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(f))
            foreach (var l in File.ReadAllLines(f))
            {
                var i = l.LastIndexOf('|');
                if (i > 0) d[l[..i]] = l[(i + 1)..];
            }
        return d;
    }

    public static void RememberServer(string seedFile, string server)
    {
        if (string.IsNullOrWhiteSpace(seedFile) || string.IsNullOrWhiteSpace(server)) return;
        var d = LoadServers();
        d[Path.GetFileName(seedFile)] = server.Trim();
        Directory.CreateDirectory(StateDir);
        File.WriteAllLines(Path.Combine(StateDir, "servers.txt"), d.Select(kv => kv.Key + "|" + kv.Value));
    }

    /// <summary>Compara un nombre de jugador escrito por el usuario con el de la seed.</summary>
    public static bool SameName(string a, string b) => NormName(a) == NormName(b);

    // La descripcion que pone Archipelago: "Seed <seed_name> was generated for <slot> - Player <n> at ..."
    static readonly System.Text.RegularExpressions.Regex DescriptionRx =
        new(@"Seed\s+(\S+)\s+was generated for\s+(.+?)\s+-\s+Player\s+\d+", System.Text.RegularExpressions.RegexOptions.Singleline);

    static string SlotFromTitle(string title) =>
        title != null && title.StartsWith("Archipelago Seed - ", StringComparison.OrdinalIgnoreCase) ? title.Substring(19).Trim() : null;

    static SeedInfo InfoFrom(string title, string description, string file)
    {
        var m = DescriptionRx.Match(description ?? "");
        return new SeedInfo(m.Success ? m.Groups[1].Value : null, m.Success ? m.Groups[2].Value.Trim() : SlotFromTitle(title), file);
    }

    // Compara nombres como lo hace Archipelago al ponerlos en nombres de archivo.
    static string NormName(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>Del AP_xxxx.zip completo, saca el .zip de KH2 del jugador pedido y lo guarda en Seeds.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string ExtractPlayerZip(string outerZip, string slot)
    {
        Log(T("Es el zip completo de la generación: buscando las seeds de KH2 adentro...", "That's the full generation zip: looking for the KH2 seeds inside..."));
        var candidates = new List<(ZipArchiveEntry Entry, SeedInfo Info, byte[] Bytes)>();
        using var outer = ZipFile.OpenRead(outerZip);
        foreach (var entry in outer.Entries.Where(e => e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
        {
            using var ms = new MemoryStream();
            using (var es = entry.Open()) es.CopyTo(ms);
            var bytes = ms.ToArray();
            try
            {
                using var inner = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
                var info = ReadZipInfo(inner, entry.Name);
                if (info != null)
                    candidates.Add((entry, info, bytes));
            }
            catch (InvalidDataException) { /* no es un zip de KH2 */ }
        }

        if (candidates.Count == 0)
            throw new UserError(T("Ese .zip no tiene ninguna seed de KH2 adentro.", "That .zip has no KH2 seed inside."));

        var names = string.Join(", ", candidates.Select(c => c.Info.Slot));
        (ZipArchiveEntry Entry, SeedInfo Info, byte[] Bytes) pick;
        if (!string.IsNullOrWhiteSpace(slot))
        {
            pick = candidates.FirstOrDefault(c => NormName(c.Info.Slot) == NormName(slot));
            if (pick.Entry == null)
                throw new UserError(T($"En ese .zip no hay una seed de KH2 para \"{slot}\".\nJugadores de KH2 adentro: {names}", $"That .zip has no KH2 seed for \"{slot}\".\nKH2 players inside: {names}"));
        }
        else if (candidates.Count == 1)
        {
            pick = candidates[0];
        }
        else
        {
            throw new UserError(T($"Ese .zip tiene varios jugadores de KH2 ({names}).\nEscribe tu nombre (slot) para elegir el tuyo.", $"That .zip has several KH2 players ({names}).\nEnter your name (slot) to pick yours."));
        }

        var dst = Path.Combine(SeedsDir, pick.Entry.Name);
        File.WriteAllBytes(dst, pick.Bytes);
        Log(T($"Seed de {pick.Info.Slot} guardada en {dst}", $"{pick.Info.Slot}'s seed saved to {dst}"));
        return dst;
    }

    /// <summary>Datos de la seed aplicada ahora (null si no hay).</summary>
    public static SeedInfo CurrentSeed()
    {
        var f = Path.Combine(StateDir, "current.txt");
        if (!File.Exists(f) || !BaseIsValid()) return null;
        var l = File.ReadAllLines(f);
        return new SeedInfo(l.Length > 1 && l[1].Length > 0 ? l[1] : null, l.Length > 2 && l[2].Length > 0 ? l[2] : null, l[0]);
    }

    // Separado para que las DLL de OpenKH se carguen despues de instalar el resolver.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static SeedInfo PatchSeed(string ymlPath, string modBase)
    {
        OpenKh.Patcher.Metadata metadata;
        using (var s = File.OpenRead(ymlPath))
            metadata = OpenKh.Patcher.Metadata.Read(s);
        if (metadata.Assets == null || metadata.Assets.Count == 0)
            throw new UserError(T("La seed no tiene assets.", "The seed has no assets."));
        if (!string.IsNullOrEmpty(metadata.Title))
            Log("Seed: " + metadata.Title);
        var info = InfoFrom(metadata.Title, metadata.Description, null);

        // Todos los archivos de "mod" que esta seed puede escribir.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in metadata.Assets)
        {
            if (asset.Game != null && !asset.Game.Equals("kh2", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrEmpty(asset.Name))
                names.Add(asset.Name);
            if (asset.Multi != null)
                foreach (var m in asset.Multi.Where(m => !string.IsNullOrEmpty(m.Name)))
                    names.Add(m.Name);
        }

        // Guardar la version "sin seed" de cada archivo antes de tocarlo.
        var absentFile = Path.Combine(StateDir, "absent.txt");
        var absent = new HashSet<string>(ReadList(absentFile), StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var saved = Path.Combine(BaseDir, name);
            if (File.Exists(saved) || absent.Contains(name))
                continue;
            var dst = Path.Combine(ModDir, name);
            if (File.Exists(dst))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(saved));
                File.Copy(dst, saved, false);
            }
            else
            {
                absent.Add(name);
            }
        }
        File.WriteAllLines(absentFile, absent);
        // Se anota ANTES de parchear: si algo falla, el proximo intento restaura bien.
        File.WriteAllLines(Path.Combine(StateDir, "applied.txt"), names);

        Log(T($"Aplicando seed ({names.Count} archivos)...", $"Applying seed ({names.Count} files)..."));
        var baseMapFile = Path.Combine(StateDir, "basemap.txt");
        var packageMap = LoadMap(baseMapFile);
        new OpenKh.Patcher.PatcherProcessor().Patch(
            Path.Combine(DataDir, "kh2"),
            ModDir,
            metadata,
            modBase,
            2,              // PC
            false,          // fastMode: igual que "Build" del Mods Manager
            packageMap,
            "kh2",
            Language,
            false,
            new Dictionary<string, bool>());
        WriteMap(baseMapFile, packageMap);
        return info;
    }

    // ------------------------------------------------------------ package map

    static ConcurrentDictionary<string, string> LoadMap(string file)
    {
        var map = new ConcurrentDictionary<string, string>();
        foreach (var line in ReadList(file))
        {
            var i = line.IndexOf(MapSeparator, StringComparison.Ordinal);
            if (i > 0)
                map[line.Substring(0, i)] = line.Substring(i + MapSeparator.Length);
        }
        return map;
    }

    // Respeta el orden de lineas del build base (el mapa tiene claves que solo se
    // diferencian en mayusculas, y no queremos cambiar cual queda despues). Solo
    // cambia el valor de las claves que toco la seed y agrega las nuevas al final.
    static void WriteMap(string baseMapFile, ConcurrentDictionary<string, string> map)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        using var w = new StreamWriter(Path.Combine(ModDir, MapFileName));
        foreach (var line in ReadList(baseMapFile))
        {
            var i = line.IndexOf(MapSeparator, StringComparison.Ordinal);
            if (i <= 0)
                continue;
            var key = line.Substring(0, i);
            if (!written.Add(key))
                continue;
            w.WriteLine(key + MapSeparator + (map.TryGetValue(key, out var v) ? v : line.Substring(i + MapSeparator.Length)));
        }
        foreach (var entry in map.Where(e => !written.Contains(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal))
            w.WriteLine(entry.Key + MapSeparator + entry.Value);
    }

    // ----------------------------------------------------------------- status

    public static string StatusText()
    {
        if (!File.Exists(Path.Combine(ModDir, MapFileName)))
            return T("No hay build. Haz un Build en el Mods Manager (sin seed).", "No build yet. Do a Build in the Mods Manager (without a seed).");
        var seeds = EnabledSeedsInManager();
        if (seeds.Count > 0)
            return T("OJO: el Mods Manager tiene una seed en la lista (", "Careful: the Mods Manager has a seed in its list (") + string.Join(", ", seeds) + T("). Quítala y haz Build.", "). Remove it and Build.");
        if (!BaseIsValid())
            return T("Build nuevo del Mods Manager, sin seed aplicada.", "New Mods Manager build, no seed applied.");
        var cur = CurrentSeed();
        if (cur == null) return T("Sin seed.", "No seed.");
        return T("Seed aplicada: ", "Seed applied: ") + (cur.Slot != null ? $"{cur.Slot} (seed {cur.SeedName ?? "?"})" : cur.FileName);
    }

    // ------------------------------------------------- comprobar con el servidor

    /// <summary>
    /// Se conecta al servidor de Archipelago y lee el paquete RoomInfo, que trae el
    /// nombre de la seed que esta corriendo. No entra a ningun slot (no aparece como
    /// jugador conectado), asi que no necesita nombre ni contraseña.
    /// </summary>
    public static async Task<string> GetServerSeedName(string server, CancellationToken ct = default)
    {
        var address = server.Trim();
        foreach (var prefix in new[] { "archipelago://", "wss://", "ws://" })
            if (address.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                address = address.Substring(prefix.Length);
        address = address.TrimEnd('/');
        if (address.Length == 0)
            throw new UserError(T("Escribe el servidor, por ejemplo archipelago.gg:38281", "Enter the server, for example archipelago.gg:38281"));
        if (!address.Contains(':'))
            address += ":38281";   // puerto por defecto de Archipelago

        var host = address.Split(':')[0].ToLowerInvariant();
        var local = host is "localhost" or "127.0.0.1" or "::1" || host.StartsWith("192.168.") || host.StartsWith("10.");
        var schemes = local ? new[] { "ws", "wss" } : new[] { "wss", "ws" };
        Exception last = null;
        foreach (var scheme in schemes)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                using var ws = new System.Net.WebSockets.ClientWebSocket();
                await ws.ConnectAsync(new Uri($"{scheme}://{address}"), timeout.Token);
                var buffer = new byte[64 * 1024];
                using var msg = new MemoryStream();
                while (true)
                {
                    var r = await ws.ReceiveAsync(buffer, timeout.Token);
                    msg.Write(buffer, 0, r.Count);
                    if (r.EndOfMessage) break;
                }
                try { await ws.CloseAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }

                using var doc = System.Text.Json.JsonDocument.Parse(msg.ToArray());
                foreach (var packet in doc.RootElement.EnumerateArray())
                    if (packet.TryGetProperty("cmd", out var cmd) && cmd.GetString() == "RoomInfo"
                        && packet.TryGetProperty("seed_name", out var seed))
                        return seed.GetString();
                throw new UserError(T("El servidor respondió, pero no mandó el nombre de la seed.", "The server answered but didn't send the seed name."));
            }
            catch (UserError) { throw; }
            catch (Exception e) { last = e; }
        }
        throw new UserError(T($"No pude conectar con {address}.\n¿El servidor está encendido y el puerto es correcto? ({last?.Message})", $"Couldn't connect to {address}.\nIs the server running and the port right? ({last?.Message})"));
    }

    /// <summary>Compara la seed aplicada con la que corre en el servidor. Devuelve (ok, mensaje).</summary>
    public static async Task<(bool Ok, string Message)> CheckAgainstServer(string server, string slot, CancellationToken ct = default)
    {
        var cur = CurrentSeed();
        if (cur == null)
            return (false, T("No hay ninguna seed aplicada.", "No seed is applied."));
        Log(T($"Conectando con {server}...", $"Connecting to {server}..."));
        var serverSeed = await GetServerSeedName(server, ct);
        Log(T($"El servidor está corriendo la seed {serverSeed}.", $"The server is running seed {serverSeed}."));
        if (cur.SeedName == null)
            return (false, T($"No pude leer el número de seed del archivo instalado ({cur.FileName}).", $"Couldn't read the seed number from the installed file ({cur.FileName})."));
        if (cur.SeedName != serverSeed)
            return (false, T($"NO COINCIDE: tienes instalada la seed {cur.SeedName}, pero el servidor corre la {serverSeed}.\nInstala el .zip de esta partida antes de jugar.",
                             $"MISMATCH: you have seed {cur.SeedName} installed, but the server is running {serverSeed}.\nInstall this game's .zip before playing."));
        if (!string.IsNullOrWhiteSpace(slot) && cur.Slot != null && NormName(cur.Slot) != NormName(slot))
            return (false, T($"La seed es la correcta, pero la instalada es la de \"{cur.Slot}\", no la de \"{slot}\".\nInstala la de tu jugador.",
                             $"Right seed, but the installed one is \"{cur.Slot}\"'s, not \"{slot}\"'s.\nInstall your own player's file."));
        return (true, T($"Todo bien: la seed instalada ({cur.Slot ?? cur.FileName}) es la que corre en {server}.", $"All good: the installed seed ({cur.Slot ?? cur.FileName}) is the one running on {server}."));
    }
}
