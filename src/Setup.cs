// Configuracion automatica de OpenKH para KH2 (PC): lo que hace el asistente del OpenKH Mods Manager,
// sin tener que instalar ni abrir el Mods Manager.
//
// Adapted from OpenKH, OpenKh.Tools.ModsManager/ViewModels/SetupWizardViewModel.cs (game detection,
// Panacea and LuaBackend install) and OpenKh.Tools.ModsManager/Services/GameDataExtractionService.cs
// (PC data extraction), Apache License 2.0. Changes: KH2 / PC only; downloads only the OpenKH files it
// needs from a pinned OpenKH release (verified by SHA256) instead of shipping with them; pins the
// LuaBackend release and checks its SHA256; backs up the game-folder files it replaces; does not
// install the Steam API file (the game is started through Steam); no dialogs (errors are exceptions).

using System.IO.Compression;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FastSeed;

public static class OpenKhSetup
{
    // OpenKH 26.12.01 = release2-1816 (commit 2fc6c2c4a9783a7ab0124e2a82cd71fcbae4404b).
    public const string OpenKhVersion = "26.12.01";
    const string OpenKhRelease = "release2-1816";
    const string OpenKhCommit = "2fc6c2c4a9783a7ab0124e2a82cd71fcbae4404b";   // codigo fuente de esa release (tools/package.ps1 lo usa)
    const string OpenKhZipUrl = "https://github.com/OpenKH/OpenKh/releases/download/release2-1816/openkh.zip";
    const string OpenKhZipSha256 = "51196349e6dce8ae211f0d42a868360f7d70954b8a0c6f1b820265b23c345b16";
    const string ZipPrefix = "openkh/Apps/";

    // LuaBackend (lo que instala el asistente): version fija, verificada.
    const string LuaBackendUrl = "https://github.com/Sirius902/LuaBackend/releases/download/v1.9.1-hook/DBGHELP.zip";
    const string LuaBackendSha256 = "61889ff6f7af080d9f65db8c5ded8e3521311999aaa23e2b62d9cf172d818fd0";

    /// <summary>Lo unico que se baja de openkh.zip (21.8 MB de 80): parcheador, extractor, Panacea y sus dependencias.</summary>
    static readonly (string Path, string Sha256)[] OpenKhFiles =
    {
        ("Antlr4.Runtime.Standard.dll", "0440e3d2c5906326e04df87d6a5272192b7d29099901ba4215ca9e0f5dca7591"),
        ("Crc32.NET.dll", "3f0bc7dac6b74ebf5c97ce58d35d61457dc84915023f625dbeacb9d84bdd6e24"),
        ("Iconic.Zlib.Netstandard.dll", "7d1530cef9ab30f68b6a7e6172a4646ced7f09531e582faf42567352e1075690"),
        ("McMaster.Extensions.CommandLineUtils.dll", "2128196ebd4fa7fcf6159d2a5548c2b9efb733eeecc7bfa0023ab0a838859b80"),
        ("Microsoft.Win32.SystemEvents.dll", "d27ecc9df37937ae9b703692f0997573727ab44ff8989b91c0adbf32894a5e5b"),
        ("NLog.dll", "b060bc2ca94089237c3a020f161cc0ba89b7a17a6dd4db6b07d58c78352c552c"),
        ("OpenKh.Bbs.dll", "1bbd5cc2ba46b44bac6e337b3abb74ad8ad8754af7cf7ec068063c11c27ecfad"),
        ("OpenKh.Command.Bdxio.dll", "f2ed983941099b40fe7205247d5d45cc412cfc66e3bbfad555caa42598c8d755"),
        ("OpenKh.Common.dll", "bea7f5e486d3387fe5a54a9bfff88757d5c20f5df75932d9ba9c9249598f4e8c"),
        ("OpenKh.Egs.dll", "0100700636ab6a01ca28b53994183d4a941cb4fe32b96d337aab9731b4bb2af9"),
        ("OpenKh.Imaging.dll", "e3b7a408cc7d57022c03133d8ea90b5f7d402c1c85c73fd15f2b5e389f9129bf"),
        ("OpenKh.Kh1.dll", "ea43f6d6476102e4e98d11662ac09e7e2809bff62ab6b7e26857016dab0db437"),
        ("OpenKh.Kh2.dll", "d26f5bc155a76bbd2b2711405cb897f4a7db966eef8a8cfc148143f4d872fa53"),
        ("OpenKh.Patcher.dll", "dc8c41d7ab995d3cc6a148b33684ed5ba3e69937aa2ac91c8a40847625959145"),
        ("OpenKh.Ps2.dll", "ffcd5b7ba3b715b17f74b553dc3acab488741d396494182b6667d5fc5b6ae1ca"),
        ("System.Buffers.dll", "accccfbe45d9f08ffeed9916e37b33e98c65be012cfff6e7fa7b67210ce1fefb"),
        ("System.Drawing.Common.dll", "acf209c04c907ddc4ceaab0bc93f489571537e123e09f84ccb859ddc4c7e7c7d"),
        ("System.Memory.dll", "bf3fb84664f4097f1a8a9bc71a51dcf8cf1a905d4080a4d290da1730866e856f"),
        ("System.Numerics.Vectors.dll", "1d3ef8698281e7cf7371d1554afef5872b39f96c26da772210a33da041ba1183"),
        ("System.Runtime.CompilerServices.Unsafe.dll", "66409f670315afe8610f17a4d3a1ee52d72b6a46c544cec97544e8385f90ad74"),
        ("Xe.dll", "e300ac745c74cd1346ca92887197aa08aee2fb9bbff17f240e4270872ad57641"),
        ("Xe.BinaryMapper.dll", "62ca729bedb1ffbad7c58b31601b74a41f8946335711bb52ee66c563695ed1fb"),
        ("YamlDotNet.dll", "9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668"),
        ("OpenKH.Panacea.dll", "75c575635b7191908d22dd8d96e748a17da18f98cb2cbafd8d3b7e6ce8943c4c"),
        ("avcodec-vgmstream-59.dll", "4d6cf54e7b3c26ef06e95bdb515a10d1e1bed3ec1ffd87ec3e5c4fbcd2a883f6"),
        ("avformat-vgmstream-59.dll", "0dde66ea268cccb67b1aa219c1ce879602b839e561a79a00c8215e2688f1a4b2"),
        ("avutil-vgmstream-57.dll", "a999856c17cfdce3c22b92b6640a7ada6c4ab4c3c6841a863770b72fa0bc19b4"),
        ("bass.dll", "4bbb323f48fa7ea549abd59ecfc30e71b574d20f52e295b7e3ebf19f07f53efe"),
        ("bass_vgmstream.dll", "1612c3500436302e0fc3c6e9b1f359c8d38f52304c59d2ae0aeadd12207caabc"),
        ("libatrac9.dll", "fe82f1ae13a798337e03942c35351997c23caadb5eb0c6b7a2dc2a521ed8b02e"),
        ("libcelt-0061.dll", "542254723d9100f91cbf18e41c4aff80287c22a9859e9e545c413d984df440ad"),
        ("libcelt-0110.dll", "bfcc51d865bb3b6a2793381bf535f23ec423feb722b46333fa8556ccdcafa61a"),
        ("libg719_decode.dll", "aad61f205ce1f1b61285f6b37b90a331ec8c6ae2f94f361714dc21a12c236960"),
        ("libmpg123-0.dll", "db9eb1d91b8eb9f47b0968201dbf6c51a9627e539a78afd9ad5f59c5d18fe4df"),
        ("libspeex-1.dll", "04dbc85fcec6c54671535bf39937a70f2dd040a81ad670a0b84de6ca17b39bff"),
        ("libvorbis.dll", "5f330a20b19b3c70dc43eedcc95891e65940fca04a77155c573efcdd4c2ca665"),
        ("swresample-vgmstream-4.dll", "688a81d31ef98a9a6143e1075b2f4c5b79bdfa51e7a14d50d662a0e916dac739"),
        ("resources/bbs.txt", "6e94b789a5c7a7603c5bbcedee63bd36bc3a4ce5039bde435de4540e3e8f3495"),
        ("resources/bbsa.txt", "4b44bcd75643f9c10a4f7f3457b7b3838601bcbfa7c5d3c7add934bf19fb21bf"),
        ("resources/ddd.txt", "10b2247680ee8848cb7c0febb480b7860dec30be204f6cf3d177f6e5fb225669"),
        ("resources/kh1idx.txt", "a51b995ea86d27c5719fbafc24e90c11cfc44992a5777c1cb3bee28f87dfbb2a"),
        ("resources/kh1pc.txt", "f8e6008fa61bd5c677a4009e16808860ad1223df2cf8aa599ca4da449d5c2b61"),
        ("resources/kh2idx.txt", "a8bd895c249ceaf27504b89c78352c4ec63a7badee98cf051c3a330e5a3473fa"),
        ("resources/launcher28.txt", "9cdc5a29b7c695af5174366732ec332f359a83ac4e9e29db7200d984da4aef96"),
        ("resources/mare.txt", "7d299eb390863c02e2677b75b4b511d0dc8261312c4731f6d3daf25731468ab5"),
        ("resources/recom.txt", "6ecdbbaa737411b4dcbeb90b8d640bd5b666e70da74fea271f0f03fce78bd4e0"),
        ("resources/settingmenu.txt", "d4e45fb58392a27d80b71cb1a6901daf5e3567878d8815b5275a32b27aaa8ba3"),
        ("resources/theater.txt", "00fc8c6d24c3d1c03a296a124b154e80f44eac1fb8750054d000f07d9201df89"),
    };

    static readonly string[] PanaceaDependencies =
    {
        "avcodec-vgmstream-59.dll", "avformat-vgmstream-59.dll", "avutil-vgmstream-57.dll", "bass.dll", "bass_vgmstream.dll",
        "libatrac9.dll", "libcelt-0061.dll", "libcelt-0110.dll", "libg719_decode.dll", "libmpg123-0.dll", "libspeex-1.dll",
        "libvorbis.dll", "swresample-vgmstream-4.dll",
    };

    const string GameExe = "KINGDOM HEARTS II FINAL MIX.exe";
    const string SteamFolderName = "KINGDOM HEARTS -HD 1.5+2.5 ReMIX-";
    /// <summary>Espacio aproximado de los datos extraidos de KH2 (original + remastered).</summary>
    public const long DataBytes = 43L * 1024 * 1024 * 1024;

    static void Log(string s) => Engine.Log(s);
    static string T(string es, string en) => Engine.T(es, en);

    // ------------------------------------------------------------------ juego

    public record Game(string Dir, string Store);   // Store: "Steam" o "EGS"

    /// <summary>Busca KH 1.5+2.5 en Steam (todas las bibliotecas) y en Epic, como "Detect Installations".</summary>
    public static List<Game> DetectGames()
    {
        var found = new List<Game>();
        void Add(string dir, string store)
        {
            if (dir != null && IsGameDir(dir) && !found.Any(g => g.Dir.Equals(dir, StringComparison.OrdinalIgnoreCase)))
                found.Add(new Game(Path.GetFullPath(dir), store));
        }

        // Steam: libraryfolders.vdf (donde este instalado Steam, no solo en Program Files).
        var steamRoots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam") };
        try
        {
            if (OperatingSystem.IsWindows() &&
                Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string sp)
                steamRoots.Insert(0, sp.Replace('/', '\\'));
        }
        catch { }
        foreach (var root in steamRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            try
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), @"""path""\s*""([^""]*)""", RegexOptions.IgnoreCase))
                {
                    var dir = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common", SteamFolderName);
                    if (File.Exists(Path.Combine(dir, "steam_api64.dll"))) Add(dir, "Steam");
                }
            }
            catch { }
        }

        // Epic: manifiestos .item del launcher.
        var manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (Directory.Exists(manifests))
            foreach (var item in Directory.EnumerateFiles(manifests, "*.item"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(item));
                    var r = doc.RootElement;
                    if (r.TryGetProperty("LaunchExecutable", out var exe) && exe.GetString() == "KINGDOM HEARTS HD 1.5+2.5 ReMIX.exe" &&
                        r.TryGetProperty("InstallLocation", out var loc) && File.Exists(Path.Combine(loc.GetString()!, "EOSSDK-Win64-Shipping.dll")))
                        Add(loc.GetString(), "EGS");
                }
                catch { }
            }
        return found;
    }

    static bool IsGameDir(string dir) =>
        File.Exists(Path.Combine(dir, GameExe)) &&
        (File.Exists(Path.Combine(dir, "Image", "dt", "kh2_first.hed")) || File.Exists(Path.Combine(dir, "Image", "en", "kh2_first.hed")));

    /// <summary>Valida una carpeta elegida a mano y deduce la tienda.</summary>
    public static Game GameFromFolder(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !IsGameDir(dir))
            throw new UserError(T($"Esa no es la carpeta de KH 1.5+2.5 (falta {GameExe} o Image\\...\\kh2_first.hed).",
                                  $"That isn't the KH 1.5+2.5 folder ({GameExe} or Image\\...\\kh2_first.hed is missing)."));
        var store = File.Exists(Path.Combine(dir, "EOSSDK-Win64-Shipping.dll")) ? "EGS" : "Steam";
        return new Game(Path.GetFullPath(dir), store);
    }

    static string ImageDir(Game g) => Path.Combine(g.Dir, "Image", g.Store == "Steam" ? "dt" : "en");

    // ------------------------------------------------------------------ todo

    public sealed class Plan
    {
        public string Root;              // carpeta de OpenKH (Apps, data, mods, mod, mods-manager.yml)
        public Game Game;
        public string DataDir;           // por defecto Root\data
        public bool SkipExtract;         // si ya hay datos
        public ISet<string> Only;        // pasos a ejecutar (null = todos): download, config, panacea, luabackend, extract
        public bool Want(string step) => Only == null || Only.Contains(step);
    }

    /// <summary>Pasos: archivos de OpenKH, configuracion, Panacea, LuaBackend, extraer datos. Reanudable.</summary>
    public static void Run(Plan plan, Action<string, double> progress, CancellationToken ct)
    {
        plan.DataDir ??= Path.Combine(plan.Root, "data");
        Directory.CreateDirectory(plan.Root);

        if (plan.Want("download"))
        {
            progress(T("Preparando componentes de OpenKH", "Preparing OpenKH components"), 0);
            DownloadOpenKh(plan.Root, f => progress(T("Preparando componentes de OpenKH", "Preparing OpenKH components"), f), ct);
        }
        if (plan.Want("config")) WriteConfig(plan);
        if (plan.Want("panacea"))
        {
            progress(T("Instalando Panacea", "Installing Panacea"), 0);
            InstallPanacea(plan.Root, plan.Game);
        }
        if (plan.Want("luabackend"))
        {
            progress(T("Instalando LuaBackend", "Installing LuaBackend"), 0);
            InstallLuaBackend(plan.Root, plan.Game, ct);
        }
        if (!plan.Want("extract")) { }
        else if (!plan.SkipExtract && !DataExtracted(plan.DataDir))
        {
            var label = T("Extrayendo datos de KH2 (15-30 min)", "Extracting KH2 game data (15-30 min)");
            progress(label, 0);
            ExtractGameData(plan.Root, plan.Game, plan.DataDir, f => progress(label, f), ct);
        }
        else Log(T("Los datos del juego ya están extraídos.", "Game data is already extracted."));
        progress(T("Listo", "Done"), 1);
    }

    static string Marker(string dataDir) => Path.Combine(dataDir, "kh2", ".kh2-ap-launcher-extracted");
    public static bool DataExtracted(string dataDir) =>
        File.Exists(Marker(dataDir)) || File.Exists(Path.Combine(dataDir, "kh2", "00objentry.bin"));

    // ------------------------------------------------------------------ descarga de OpenKH

    static HttpClient NewHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KH2-AP-Launcher/1.2");
        return http;
    }

    /// <summary>
    /// Baja de openkh.zip (release fijo) solo los archivos de OpenKhFiles. Lee el zip por partes (HTTP Range):
    /// primero su indice y luego cada archivo. Si el servidor no deja, baja el zip completo y verifica su SHA256.
    /// Cada archivo se verifica con su SHA256 antes de quedar en Apps\.
    /// </summary>
    public static void DownloadOpenKh(string root, Action<double> progress, CancellationToken ct)
    {
        var apps = Path.Combine(root, "Apps");
        var missing = OpenKhFiles.Where(f => !HashMatches(Path.Combine(apps, f.Path), f.Sha256)).ToList();
        if (missing.Count == 0)
        {
            Log(T($"Componentes de OpenKH {OpenKhVersion} ya instalados.", $"OpenKH {OpenKhVersion} components already installed."));
            progress(1);
            return;
        }
        Log(T($"Descargando {missing.Count} archivos de OpenKH {OpenKhVersion} ({OpenKhRelease})...",
              $"Downloading {missing.Count} files from OpenKH {OpenKhVersion} ({OpenKhRelease})..."));
        using var http = NewHttp();
        HttpRangeStream remote = null;
        try { remote = HttpRangeStream.Open(http, OpenKhZipUrl); }
        catch (NotSupportedException) { }

        if (remote != null)
        {
            using (remote)
            using (var zip = new ZipArchive(remote, ZipArchiveMode.Read))
                ExtractVerified(zip, missing, apps, progress, ct);
            Log(T($"Descargados {remote.BytesDownloaded / 1048576.0:0.0} MB (de {remote.Length / 1048576.0:0} MB del paquete completo).",
                  $"Downloaded {remote.BytesDownloaded / 1048576.0:0.0} MB (out of the {remote.Length / 1048576.0:0} MB full package)."));
            return;
        }

        // Sin descargas parciales: el zip completo, verificado.
        var tmp = Path.Combine(root, "openkh.zip.download");
        try
        {
            DownloadFile(http, OpenKhZipUrl, tmp, OpenKhZipSha256, f => progress(f * 0.9), ct);
            using var zip = ZipFile.OpenRead(tmp);
            ExtractVerified(zip, missing, apps, f => progress(0.9 + f * 0.1), ct);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    static void ExtractVerified(ZipArchive zip, List<(string Path, string Sha256)> files, string apps, Action<double> progress, CancellationToken ct)
    {
        var done = 0;
        foreach (var (rel, sha) in files)
        {
            ct.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(ZipPrefix + rel)
                        ?? throw new UserError(T($"El paquete de OpenKH no trae {rel}.", $"The OpenKH package doesn't contain {rel}."));
            var dst = Path.Combine(apps, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            var tmp = dst + ".download";
            entry.ExtractToFile(tmp, true);
            if (!HashMatches(tmp, sha))
            {
                File.Delete(tmp);
                throw new UserError(T($"{rel} no coincide con la versión esperada de OpenKH (SHA256). Vuelve a intentarlo.",
                                      $"{rel} doesn't match the expected OpenKH version (SHA256). Try again."));
            }
            File.Move(tmp, dst, true);
            progress(++done / (double)files.Count);
        }
    }

    static bool HashMatches(string file, string sha256)
    {
        if (!File.Exists(file)) return false;
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    static void DownloadFile(HttpClient http, string url, string dst, string sha256, Action<double> progress, CancellationToken ct)
    {
        using var resp = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult();
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        using (var src = resp.Content.ReadAsStream(ct))
        using (var file = File.Create(dst))
        {
            var buf = new byte[1 << 16];
            long got = 0;
            int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                file.Write(buf, 0, n);
                got += n;
                if (total > 0) progress(got / (double)total);
            }
        }
        if (!HashMatches(dst, sha256))
        {
            File.Delete(dst);
            throw new UserError(T($"La descarga de {url} no coincide con la esperada (SHA256). Vuelve a intentarlo.",
                                  $"The download from {url} doesn't match the expected file (SHA256). Try again."));
        }
    }

    /// <summary>Stream de solo lectura sobre un archivo remoto, por peticiones HTTP Range (con cache de 1 MB).</summary>
    sealed class HttpRangeStream : Stream
    {
        const int Chunk = 1 << 20;
        readonly HttpClient http;
        readonly string url;
        Uri target;
        long position;
        byte[] buffer = Array.Empty<byte>();
        long bufferStart = -1;
        public long BytesDownloaded { get; private set; }

        HttpRangeStream(HttpClient http, string url) { this.http = http; this.url = url; }

        public static HttpRangeStream Open(HttpClient http, string url)
        {
            var s = new HttpRangeStream(http, url);
            s.Probe();
            return s;
        }

        // GitHub redirige a una URL firmada: se resuelve una vez y se usa para todas las partes.
        void Probe()
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Range = new RangeHeaderValue(0, 0);
            using var resp = http.Send(req, HttpCompletionOption.ResponseHeadersRead);
            if (resp.StatusCode != System.Net.HttpStatusCode.PartialContent || resp.Content.Headers.ContentRange?.Length is not long total)
                throw new NotSupportedException();
            length = total;
            target = resp.RequestMessage!.RequestUri;
        }

        long length;
        public override long Length => length;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Position { get => position; set => position = value; }

        public override int Read(byte[] dst, int offset, int count)
        {
            if (position >= length || count == 0) return 0;
            if (bufferStart < 0 || position < bufferStart || position >= bufferStart + buffer.Length)
                Fill(position);
            var n = (int)Math.Min(count, bufferStart + buffer.Length - position);
            Array.Copy(buffer, position - bufferStart, dst, offset, n);
            position += n;
            return n;
        }

        void Fill(long start)
        {
            var end = Math.Min(length, start + Chunk) - 1;
            for (var attempt = 0; ; attempt++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, target);
                req.Headers.Range = new RangeHeaderValue(start, end);
                using var resp = http.Send(req);
                if (resp.StatusCode == System.Net.HttpStatusCode.PartialContent)
                {
                    var data = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    if (data.Length != end - start + 1) throw new IOException("Short read from " + url);
                    buffer = data;
                    bufferStart = start;
                    BytesDownloaded += data.Length;
                    return;
                }
                if (attempt >= 2) throw new IOException($"HTTP {(int)resp.StatusCode} reading {url}");
                Probe();   // la URL firmada caduco: pedir otra
            }
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => position + offset, _ => length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    // ------------------------------------------------------------------ configuracion

    /// <summary>mods-manager.yml con los mismos campos que escribe el asistente (asi el OpenKH Mods Manager tambien lo entiende).</summary>
    static void WriteConfig(Plan plan)
    {
        var cfg = Path.Combine(plan.Root, "mods-manager.yml");
        File.WriteAllText(cfg, string.Join("\r\n", new[]
        {
            "wizardVersionNumber: 1",
            $"extractedGameDataPath: {Path.GetFullPath(plan.DataDir)}",
            "installedModsPath: ",
            "installedCollectionsPath: ",
            "compiledModPath: ",
            "gameEdition: 2",
            "isoLocationKH2: ",
            "isoLocationKH1: ",
            "isoLocationRecom: ",
            "openKhGameEngineLocation: ",
            "pcsx2Location: ",
            $"pcReleaseLocation: {plan.Game.Dir}",
            "pcReleaseLocationKH3D: ",
            "pcReleaseLanguage: en",
            "regionId: 0",
            "panaceaInstalled: true",
            "showConsole: false",
            "debugLog: false",
            "soundDebug: false",
            "enableCache: true",
            "quickMenu: false",
            "enablePatching: false",
            "autoUpdateMods: false",
            $"pcVersion: {plan.Game.Store}",
            "steamAPITrick1525: false",
            "steamAPITrick28: false",
            "gamesToExtract:",
            "- kh2",
            "skipRemastered: false",
            "launchGame: kh2",
            "darkMode: true",
            "yamlGenPrefs: []",
            "updated: false",
            ""
        }));
        var list = Path.Combine(plan.Root, "mods-KH2.txt");
        if (!File.Exists(list)) File.WriteAllText(list, "");
        Directory.CreateDirectory(Path.Combine(plan.Root, "mods", "kh2"));
        Directory.CreateDirectory(Path.Combine(plan.Root, "mod", "kh2"));
        File.WriteAllText(Path.Combine(plan.Root, "openkh-release"), OpenKhRelease);
        Log(T("Configuración de OpenKH escrita.", "OpenKH configuration written."));
    }

    // Copia lo que se va a reemplazar en la carpeta del juego (Root\backup\<fecha>\).
    static void Backup(string root, string file)
    {
        if (!File.Exists(file)) return;
        var dir = Path.Combine(root, "backup", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        File.Copy(file, Path.Combine(dir, Path.GetFileName(file)), true);
    }

    // ------------------------------------------------------------------ Panacea

    /// <summary>Igual que "Install Panacea" (Windows): DBGHELP.dll, dependencies\ y panacea_settings.txt.</summary>
    public static void InstallPanacea(string root, Game game)
    {
        var apps = Path.Combine(root, "Apps");
        var modPath = Path.GetFullPath(Path.Combine(root, "mod"));
        var settings = Path.Combine(game.Dir, "panacea_settings.txt");
        if (File.Exists(settings))
        {
            var old = File.ReadLines(settings).FirstOrDefault(l => l.StartsWith("mod_path="))?[9..];
            if (old != null && !old.Equals(modPath, StringComparison.OrdinalIgnoreCase))
                Log(T($"Panacea apuntaba a {old}; ahora apunta a {modPath} (copia de seguridad en backup\\).",
                      $"Panacea pointed to {old}; it now points to {modPath} (backup in backup\\)."));
        }
        foreach (var f in new[] { "DBGHELP.dll", "version.dll", "panacea_settings.txt" })
            Backup(root, Path.Combine(game.Dir, f));

        File.Copy(Path.Combine(apps, "OpenKH.Panacea.dll"), Path.Combine(game.Dir, "DBGHELP.dll"), true);
        File.Delete(Path.Combine(game.Dir, "version.dll"));
        var deps = Path.Combine(game.Dir, "dependencies");
        Directory.CreateDirectory(deps);
        foreach (var d in PanaceaDependencies)
            File.Copy(Path.Combine(apps, d), Path.Combine(deps, d), true);
        File.WriteAllLines(settings, new[] { $"mod_path={modPath}", $"show_console={false}" });
        Log(T("Panacea instalado en la carpeta del juego.", "Panacea installed in the game folder."));
    }

    // ------------------------------------------------------------------ LuaBackend

    /// <summary>Igual que "Install and Configure Lua Backend" para KH2: LuaBackend.dll + LuaBackend.toml con los scripts de tus mods.</summary>
    public static void InstallLuaBackend(string root, Game game, CancellationToken ct)
    {
        var tmpZip = Path.Combine(root, "LuaBackend.zip.download");
        using (var http = NewHttp())
            DownloadFile(http, LuaBackendUrl, tmpZip, LuaBackendSha256, _ => { }, ct);
        try
        {
            using var zip = ZipFile.OpenRead(tmpZip);
            var dll = zip.GetEntry("DBGHELP.dll") ?? throw new UserError("LuaBackend: DBGHELP.dll missing in the zip.");
            var toml = zip.GetEntry("LuaBackend.toml") ?? throw new UserError("LuaBackend: LuaBackend.toml missing in the zip.");
            Backup(root, Path.Combine(game.Dir, "LuaBackend.dll"));
            Backup(root, Path.Combine(game.Dir, "LuaBackend.toml"));
            dll.ExtractToFile(Path.Combine(game.Dir, "LuaBackend.dll"), true);

            string config;
            using (var r = new StreamReader(toml.Open())) config = r.ReadToEnd();
            config = config.Replace("\\", "/").Replace("\\\\", "/");
            var modRoot = Path.GetFullPath(Path.Combine(root, "mod"));
            var index = config.IndexOf("true }", config.IndexOf("[kh2]", StringComparison.Ordinal), StringComparison.Ordinal) + 6;
            config = config.Insert(index, (", {path = \"" + Path.Combine(modRoot, "kh2/scripts\" , relative = false}")).Replace("\\", "/"));
            if (game.Store == "Steam")
                foreach (var (section, docs) in new[]
                         {
                             ("[kh3d]", "KINGDOM HEARTS HD 2.8 Final Chapter Prologue"), ("[recom]", "KINGDOM HEARTS HD 1.5+2.5 ReMIX"),
                             ("[bbs]", "KINGDOM HEARTS HD 1.5+2.5 ReMIX"), ("[kh2]", "KINGDOM HEARTS HD 1.5+2.5 ReMIX"),
                             ("[kh1]", "KINGDOM HEARTS HD 1.5+2.5 ReMIX"),
                         })
                {
                    var s = config.IndexOf(section, StringComparison.Ordinal);
                    if (s < 0) continue;
                    var egs = config.IndexOf($"game_docs = \"{docs}\"", s, StringComparison.Ordinal);
                    var steam = config.IndexOf($"# game_docs = \"My Games/{docs}\"", s, StringComparison.Ordinal);
                    if (egs > 0 && steam > 0)
                    {
                        config = config.Remove(steam, 2);
                        config = config.Insert(egs, "# ");
                    }
                }
            File.WriteAllText(Path.Combine(game.Dir, "LuaBackend.toml"), config);
        }
        finally { try { File.Delete(tmpZip); } catch { } }
        Log(T("LuaBackend instalado y configurado.", "LuaBackend installed and configured."));
    }

    // ------------------------------------------------------------------ extraer datos

    /// <summary>Igual que "Extract Game Data" (PC, solo KH2): Image\dt (Steam) o Image\en (Epic) → data\kh2.</summary>
    public static void ExtractGameData(string root, Game game, string dataDir, Action<double> progress, CancellationToken ct)
    {
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dataDir))!).AvailableFreeSpace;
        if (free < DataBytes)
            throw new UserError(T($"Hacen falta unos {DataBytes >> 30} GB libres para los datos del juego y hay {free >> 30} GB en {Path.GetPathRoot(dataDir)}.",
                                  $"About {DataBytes >> 30} GB of free space is needed for the game data and {Path.GetPathRoot(dataDir)} has {free >> 30} GB."));
        Engine.UseOpenKhApps(Path.Combine(root, "Apps"));
        // OpenKH lee sus listas de nombres de <carpeta del programa>\resources: se apunta a Apps mientras se extrae.
        var previous = AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY");
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", Path.GetFullPath(Path.Combine(root, "Apps")) + Path.DirectorySeparatorChar);
        try
        {
            var outDir = Path.Combine(dataDir, "kh2");
            Directory.CreateDirectory(outDir);
            File.Delete(Marker(dataDir));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ExtractKh2(ImageDir(game), outDir, progress, ct);
            File.WriteAllText(Marker(dataDir), $"{OpenKhRelease}\r\n{DateTime.Now:s}\r\n");
            Log(T($"Datos extraídos en {sw.Elapsed.TotalMinutes:0.0} min.", $"Game data extracted in {sw.Elapsed.TotalMinutes:0.0} min."));
        }
        finally { AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", previous); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ExtractKh2(string imageDir, string outDir, Action<double> progress, CancellationToken ct)
    {
        var parts = new[] { "first", "second", "third", "fourth", "fifth", "sixth" };
        long total = 0, done = 0;
        foreach (var p in parts)
            using (var s = File.OpenRead(Path.Combine(imageDir, $"kh2_{p}.hed")))
                total += OpenKh.Egs.Hed.Read(s).Count();

        var lastReport = 0.0;
        foreach (var p in parts)
        {
            using var hed = File.OpenRead(Path.Combine(imageDir, $"kh2_{p}.hed"));
            using var img = File.OpenRead(Path.Combine(imageDir, $"kh2_{p}.pkg"));
            foreach (var entry in OpenKh.Egs.Hed.Read(hed))
            {
                ct.ThrowIfCancellationRequested();
                var hash = OpenKh.Egs.Helpers.ToString(entry.MD5);
                if (!OpenKh.Egs.EgsTools.Names.TryGetValue(hash, out var fileName))
                    fileName = $"{hash}.dat";
                try
                {
                    var output = Path.Combine(outDir, fileName);
                    OpenKh.Egs.EgsTools.CreateDirectoryForFile(output);
                    img.Position = entry.Offset;
                    var hdAsset = new OpenKh.Egs.EgsHdAsset(img);
                    File.WriteAllBytes(output, hdAsset.OriginalData);

                    var remastered = Path.Combine(outDir, "remastered", fileName);
                    foreach (var asset in hdAsset.Assets)
                    {
                        var assetFile = Path.Combine(OpenKh.Egs.EgsTools.GetHDAssetFolder(remastered), asset);
                        OpenKh.Egs.EgsTools.CreateDirectoryForFile(assetFile);
                        File.WriteAllBytes(assetFile, hdAsset.RemasteredAssetsDecompressedData[asset]);
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    throw new UserError(T($"No se pudo extraer {fileName} de kh2_{p}.pkg: {e.Message}\n¿Verificaste los archivos del juego en Steam/Epic?",
                                          $"Couldn't extract {fileName} from kh2_{p}.pkg: {e.Message}\nDid you verify the game files in Steam/Epic?"));
                }
                done++;
                var f = done / (double)total;
                if (f - lastReport >= 0.002) { lastReport = f; progress(f); }
            }
        }
        progress(1);
    }
}
