using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace FastSeed;

/// <summary>
/// The official KH2 Client of the user's Archipelago installation, running without its window.
/// It lives in a second process of this same .exe (--ap-client) that hosts Archipelago's own Python and
/// runs ApClient.py; both sides talk with one JSON per line. Nothing in the Archipelago folder is changed.
/// </summary>
sealed class ApClient
{
    const string Switch = "--ap-client";
    readonly Process process;
    readonly object writing = new();

    /// <summary>One event of ApClient.py. Raised on a background thread.</summary>
    public event Action<ApClient, JsonElement> Received;
    /// <summary>The process ended, with the last lines it wrote if it failed. Raised on a background thread.</summary>
    public event Action<ApClient, string> Exited;

    public ApClient(string archipelago)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = archipelago,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        info.ArgumentList.Add(Switch);
        info.Environment["KH2AP_ARCHIPELAGO"] = archipelago;
        info.Environment["PYTHONHOME"] = archipelago;
        info.Environment["PYTHONPATH"] = Path.Combine(archipelago, "lib", "library.zip") + ";" + Path.Combine(archipelago, "lib");
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["PYTHONNOUSERSITE"] = "1";
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        process = new Process { StartInfo = info };
    }

    public void Start()
    {
        process.Start();
        _ = Task.Run(Read);
    }

    async Task Read()
    {
        var tail = new Queue<string>();
        void Keep(string line) { lock (tail) { tail.Enqueue(line); if (tail.Count > 12) tail.Dequeue(); } }
        var errors = Task.Run(async () => { while (await process.StandardError.ReadLineAsync() is { } line) Keep(line); });
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            JsonElement message;
            try { using var doc = JsonDocument.Parse(line); message = doc.RootElement.Clone(); }
            catch (JsonException) { Keep(line); continue; }
            if (message.GetProperty("ev").GetString() == "log") Keep(message.GetProperty("text").GetString());
            Received?.Invoke(this, message);
        }
        await errors;
        await process.WaitForExitAsync();
        Exited?.Invoke(this, process.ExitCode == 0 ? null : string.Join("\n", tail));
    }

    public void Connect(string server, string slot, string password) => Write(new { cmd = "connect", server, slot, password });
    public void Say(string text) => Write(new { cmd = "input", text });

    /// <summary>Asks it to save and leave. Closing its input does the same, so it never outlives the launcher.</summary>
    public void Stop()
    {
        Write(new { cmd = "exit" });
        try { process.StandardInput.Close(); } catch { }
    }

    void Write(object message)
    {
        try
        {
            lock (writing)
            {
                process.StandardInput.WriteLine(JsonSerializer.Serialize(message));
                process.StandardInput.Flush();
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* it already ended: Exited reports it */ }
    }

    // ------------------------------------------------------------- Archipelago's folder

    static string PythonDll(string dir) => Directory.Exists(dir)
        ? Directory.GetFiles(dir, "python3*.dll").FirstOrDefault(f => Path.GetFileName(f).Length > "python3.dll".Length)
        : null;

    public static bool IsArchipelago(string dir) =>
        !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "lib", "library.zip")) && PythonDll(dir) != null;

    /// <summary>The Archipelago installation: the folder chosen by the user, the one Windows lists as installed, or the default one.</summary>
    public static string FindArchipelago(string chosen)
    {
        if (IsArchipelago(chosen)) return chosen;
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var list = root.OpenSubKey(uninstall);
                    foreach (var name in list?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var app = list.OpenSubKey(name);
                        if (app?.GetValue("DisplayName") is string title && title.StartsWith("Archipelago", StringComparison.OrdinalIgnoreCase)
                            && app.GetValue("InstallLocation") is string dir && IsArchipelago(dir))
                            return dir.TrimEnd('\\');
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Archipelago");
        return IsArchipelago(usual) ? usual : null;
    }

    // ------------------------------------------------------------- the second process

    /// <summary>True if this process is the client and not the launcher; code is what it must return.</summary>
    public static bool IsHost(string[] args, out int code)
    {
        code = 0;
        if (args.Length == 0 || args[0] != Switch) return false;
        code = Host(Environment.GetEnvironmentVariable("KH2AP_ARCHIPELAGO"));
        return true;
    }

    static int Host(string archipelago)
    {
        if (!IsArchipelago(archipelago)) return 2;
        SetDllDirectoryW(archipelago);
        using var stream = typeof(ApClient).Assembly.GetManifestResourceStream("ApClient.py");
        var script = new StreamReader(stream, Encoding.UTF8).ReadToEnd();
        var python = NativeLibrary.Load(PythonDll(archipelago));
        var main = Marshal.GetDelegateForFunctionPointer<PyMain>(NativeLibrary.GetExport(python, "Py_Main"));
        var args = new[] { "KH2 Client", "-c", script };
        return main(args.Length, args);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectoryW(string path);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int PyMain(int count, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] args);
}
