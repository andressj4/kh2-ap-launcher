// Partidas guardadas separadas por seed.
//
// KH2 guarda TODO (las 99 ranuras y el autoguardado de Enablers, que es la ranura 99) en un solo archivo,
// KHIIFM_WW.png, en Documentos. Aqui cada seed tiene su propia copia de ese archivo: al cambiar de seed se
// guarda la de la anterior y se pone la de la nueva (o una vacia si nunca se jugo).
//
// Orden pensado para no perder nada si algo falla a la mitad:
//   1. copiar las partidas del juego a la carpeta de su seed (y comprobar la copia)
//   2. anotar el cambio pendiente
//   3. poner las de la seed nueva
//   4. anotar la nueva como duena

using System.Buffers.Binary;
using System.Text;

namespace FastSeed;

public static class Saves
{
    const string NoSeed = "no-seed";
    static string T(string es, string en) => Engine.T(es, en);

    /// <summary>Documentos (o --saves=carpeta, para pruebas).</summary>
    public static string Root;

    static string Documents => Root ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    /// <summary>Fuera de la carpeta del launcher: asi sigue valiendo si se mueve o se descarga una version nueva en otro lado.</summary>
    public static string Library => Path.Combine(Documents, "My Games", "KH2 AP Launcher", "Saves");
    static string OwnerFile => Path.Combine(Library, "owner.txt");

    // Steam usa "My Games"; Epic, Documentos directamente.
    static IEnumerable<string> GameRoots => new[]
    {
        Path.Combine(Documents, "My Games", "KINGDOM HEARTS HD 1.5+2.5 ReMIX"),
        Path.Combine(Documents, "KINGDOM HEARTS HD 1.5+2.5 ReMIX"),
    };

    static List<string> LiveFiles() => GameRoots.Where(Directory.Exists)
        .SelectMany(r => Directory.EnumerateFiles(r, "KHIIFM*.png", SearchOption.AllDirectories)).ToList();

    static string FolderOf(string owner) => Path.Combine(Library, owner);
    static string StoredPath(string owner, string live) => Path.Combine(FolderOf(owner), Path.GetRelativePath(Documents, live));

    static string KeyOf(Engine.SeedInfo seed)
    {
        if (seed == null) return NoSeed;
        var name = seed.SeedName == null ? Path.GetFileNameWithoutExtension(seed.FileName)
                 : (seed.Slot != null ? seed.Slot + " - " : "") + "seed " + seed.SeedName;
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim(' ', '.');
    }

    static (string Owner, string Pending) ReadOwner()
    {
        if (!File.Exists(OwnerFile)) return (null, null);
        var l = File.ReadAllLines(OwnerFile);
        return (l.Length > 0 && l[0].Length > 0 ? l[0] : null, l.Length > 1 && l[1].Length > 0 ? l[1] : null);
    }

    static void WriteOwner(string owner, string pending = null)
    {
        Directory.CreateDirectory(Library);
        WriteSafely(OwnerFile, Encoding.UTF8.GetBytes(owner + "\n" + pending));
    }

    /// <summary>
    /// La primera vez, sin seed instalada pero con partidas en el juego: pregunta si son de la seed que se va a
    /// instalar (recibe cuantas hay). Sin interfaz se quedan en "sin seed".
    /// </summary>
    public static Func<int, bool> AskIfNextOwns;

    /// <summary>Antes de cambiar de seed: si es la primera vez, las partidas que hay son de la seed instalada.</summary>
    public static void BeforeChange(bool installing)
    {
        try
        {
            if (ReadOwner().Owner != null) return;
            var current = Engine.CurrentSeed();
            if (current != null) WriteOwner(KeyOf(current));
            else if (installing && !(Count() is > 0 and var n && AskIfNextOwns?.Invoke(n) == true)) WriteOwner(NoSeed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UserError(T("No pude preparar las partidas guardadas: ", "Couldn't prepare the save files: ") + e.Message);
        }
    }

    /// <summary>Pone en el juego las partidas de la seed instalada. Si ya estan, no hace nada.</summary>
    public static void Sync()
    {
        var current = Engine.CurrentSeed();
        var target = KeyOf(current);
        var (owner, pending) = ReadOwner();
        if (owner == null)
        {
            if (current != null) WriteOwner(target);
            return;
        }
        if (pending == null && owner.Equals(target, StringComparison.OrdinalIgnoreCase)) return;
        if (Engine.GameIsRunning())
        {
            Engine.Log(T("KH2 está abierto: las partidas guardadas se cambian cuando lo cierres y pulses ▶ Jugar KH2.",
                         "KH2 is running: the save files will be switched once you close it and press ▶ Play KH2."));
            return;
        }

        // Todo lo que hay que escribir se prepara antes de tocar nada.
        var live = LiveFiles();
        var writes = new List<(string Path, byte[] Data)>();
        foreach (var file in live)
        {
            var stored = StoredPath(target, file);
            var data = File.Exists(stored) ? File.ReadAllBytes(stored) : KhSave.Empty(File.ReadAllBytes(file));
            if (data == null)
            {
                Engine.Log(T("No reconozco el formato de tus partidas guardadas, así que no las separo por seed: ", "I don't recognize your save file's format, so saves are not kept per seed: ") + file);
                return;
            }
            writes.Add((file, data));
        }
        if (Directory.Exists(FolderOf(target)))
            foreach (var stored in Directory.EnumerateFiles(FolderOf(target), "KHIIFM*.png", SearchOption.AllDirectories))
            {
                var file = Path.Combine(Documents, Path.GetRelativePath(FolderOf(target), stored));
                if (!live.Contains(file, StringComparer.OrdinalIgnoreCase)) writes.Add((file, File.ReadAllBytes(stored)));
            }

        try
        {
            if (pending == null)
            {
                // La primera vez se deja ademas una copia aparte que nunca se vuelve a tocar.
                if (!Directory.Exists(FolderOf("_original")))
                    foreach (var file in live) Store("_original", file);
                foreach (var file in live) Store(owner, file);
                WriteOwner(owner, target);
            }
            else
            {
                // Un cambio anterior quedo a la mitad. Las de la seed vieja ya estan guardadas; si el archivo
                // del juego no es ninguno de los conocidos (se jugo entremedio), se aparta una copia.
                foreach (var file in live)
                {
                    var now = File.ReadAllBytes(file);
                    bool Same(string who) => File.Exists(StoredPath(who, file)) && now.AsSpan().SequenceEqual(File.ReadAllBytes(StoredPath(who, file)));
                    if (!Same(owner) && !Same(pending) && KhSave.Count(now) != 0) Store("_recovered " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"), file);
                }
                WriteOwner(owner, target);
            }
            foreach (var (path, data) in writes) WriteSafely(path, data);
            WriteOwner(target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UserError(T("No pude cambiar las partidas guardadas (las tuyas están a salvo en ", "Couldn't switch the save files (yours are safe in ") + Library + "): " + e.Message);
        }

        var n = Count();
        Engine.Log(T($"Partidas guardadas: guardé las de \"{Label(owner)}\" y puse las de \"{Label(target)}\" ", $"Save files: stored the ones from \"{Label(owner)}\" and loaded the ones from \"{Label(target)}\" ")
                   + (n > 0 ? T($"({n} en total).", $"({n} in total).") : T("(vacías: empieza una partida nueva).", "(empty: start a new game).")));
    }

    static string Label(string owner) => owner == NoSeed ? T("sin seed", "no seed") : owner;

    /// <summary>Cuantas partidas hay ahora en el juego (con el autoguardado), sin contar los datos del sistema.</summary>
    public static int Count() => LiveFiles().Sum(f => Math.Max(0, KhSave.Count(File.ReadAllBytes(f))));

    static void Store(string owner, string live)
    {
        var data = File.ReadAllBytes(live);
        var dst = StoredPath(owner, live);
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        if (File.Exists(dst))
        {
            if (File.ReadAllBytes(dst).AsSpan().SequenceEqual(data)) return;
            File.Copy(dst, dst + ".bak", true);   // la version anterior, por si acaso
        }
        WriteSafely(dst, data);
        if (!File.ReadAllBytes(dst).AsSpan().SequenceEqual(data)) throw new IOException(T("la copia no quedó igual: ", "the copy doesn't match: ") + dst);
    }

    // Escribe al lado y luego reemplaza: nunca queda un archivo a medias. La fecha queda en "ahora", para
    // que Steam Cloud tome este archivo como el mas nuevo.
    static void WriteSafely(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, true);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}

/// <summary>
/// Formato de KHIIFM_WW.png: una imagen PNG con un bloque "sqEX" que tiene un indice de 100 entradas
/// (datos del sistema + 99 ranuras, con el nombre al principio) y detras 100 espacios del mismo tamano.
/// </summary>
static class KhSave
{
    const int ChunkSize = 0x6AB000, Index = 0x10, EntrySize = 0x158, Entries = 100, SlotSize = 0x10FC0;
    const int Data = Index + EntrySize * Entries;
    static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>Posicion del contenido del bloque sqEX, o -1 si no es un archivo de partidas valido.</summary>
    static int Find(byte[] f)
    {
        if (f.Length < 8 || !f.AsSpan(0, 8).SequenceEqual(Signature)) return -1;
        long o = 8;
        while (o + 12 <= f.Length)
        {
            var n = BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan((int)o));
            if (o + 12 + n > f.Length) return -1;
            if (f.AsSpan((int)o + 4, 4).SequenceEqual("sqEX"u8))
            {
                var at = (int)o + 8;
                if (n != ChunkSize || BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at + ChunkSize)) != Crc(f.AsSpan(at - 4, ChunkSize + 4))) return -1;
                for (var i = 1; i < Entries; i++)   // la 0 (sistema) va cifrada
                {
                    var name = f.AsSpan(at + Index + EntrySize * i, 14);
                    if (name[0] != 0 && !name.SequenceEqual("BISLPM-66675FM"u8)) return -1;
                }
                return at;
            }
            o += 12 + n;
        }
        return -1;
    }

    /// <summary>Partidas guardadas en el archivo; -1 si no se reconoce.</summary>
    public static int Count(byte[] f)
    {
        var at = Find(f);
        return at < 0 ? -1 : Enumerable.Range(1, Entries - 1).Count(i => f[at + Index + EntrySize * i] != 0);
    }

    /// <summary>
    /// El mismo archivo sin partidas (conserva los datos del sistema). Es mejor que borrarlo: si falta, Steam
    /// Cloud puede volver a bajar el de la otra seed.
    /// </summary>
    public static byte[] Empty(byte[] f)
    {
        var at = Find(f);
        if (at < 0) return null;
        var r = (byte[])f.Clone();
        Array.Clear(r, at + Index + EntrySize, EntrySize * (Entries - 1));
        Array.Clear(r, at + Data + SlotSize, SlotSize * (Entries - 1));
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(at + ChunkSize), Crc(r.AsSpan(at - 4, ChunkSize + 4)));
        return r;
    }

    static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        return ~c;
    }
}
