// Linea de comandos de FastSeed (la usan "Cambiar Seed.bat" y "Quitar Seed.bat").
//   FastSeed apply <seed.zip | carpeta> [--slot=Nombre]
//                                          aplica una seed (acepta el AP_xxxx.zip completo con --slot)
//   FastSeed check <host:puerto> [--slot=Nombre]
//                                          compara la seed aplicada con la del servidor
//   FastSeed remove                        quita la seed aplicada (vuelve a la base)
//   FastSeed status                        muestra el estado
//   FastSeed doctor                        revisa mods / Panacea / LuaBackend
//   FastSeed fixmods [--yes]               arregla la lista de mods (orden, obligatorios, conflictos)
//   FastSeed installmod <autor/repo|link|archivo> [--force]
//                                          instala un mod (GitHub, Codeberg, .zip, .kh2pcpatch, .lua) y lo activa
//   FastSeed build                         compila los mods (igual que Build Only) y reaplica la seed
//   FastSeed mods                          lista los mods instalados (activados en orden de prioridad)
//   FastSeed play                          abre KH2 (igual que Run Only)
//   --lang=es|en                           idioma (por defecto el de la interfaz; ingles si no hay)

using System.Text;
using FastSeed;

internal static class Program
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            Engine.Init(args);
            var positional = args.Where(a => !a.StartsWith("--")).ToList();
            var command = positional.Count > 0 ? positional[0].ToLowerInvariant() : "status";
            switch (command)
            {
                case "apply":
                    if (positional.Count < 2)
                        throw new UserError(Engine.T("Falta la seed. Uso: FastSeed apply <seed.zip>", "Missing seed. Usage: FastSeed apply <seed.zip>"));
                    Engine.Apply(positional[1], args.FirstOrDefault(a => a.StartsWith("--slot="))?.Substring(7));
                    break;
                case "doctor":
                    var checks = Engine.CheckSetup();
                    foreach (var c in checks)
                    {
                        Console.ForegroundColor = c.Level switch { Engine.CheckLevel.Ok => ConsoleColor.Green, Engine.CheckLevel.Warn => ConsoleColor.Yellow, Engine.CheckLevel.Info => ConsoleColor.DarkGray, _ => ConsoleColor.Red };
                        Console.WriteLine((c.Level switch { Engine.CheckLevel.Ok => "[OK]   ", Engine.CheckLevel.Warn => Engine.T("[AVISO]", "[WARN] "), Engine.CheckLevel.Info => "[--]   ", _ => "[ERROR]" }) + " " + c.Text);
                    }
                    Console.ResetColor();
                    return checks.Any(c => c.Level == Engine.CheckLevel.Error) ? 3 : 0;
                case "fixmods":
                {
                    var (list, changes) = Engine.PlanModFixes();
                    if (changes.Count == 0) { Console.WriteLine(Engine.T("Nada que arreglar.", "Nothing to fix.")); break; }
                    foreach (var ch in changes) Console.WriteLine("- " + ch);
                    if (args.Contains("--yes")) Engine.SaveModList(list);
                    else Console.WriteLine(Engine.T("(Usa --yes para aplicar.)", "(Use --yes to apply.)"));
                    break;
                }
                case "installmod":
                {
                    if (positional.Count < 2) throw new UserError("FastSeed installmod <author/repo | link | file.zip/.kh2pcpatch/.lua> [--force]");
                    Engine.InstallAndEnable(positional[1], args.Contains("--force"));
                    Console.WriteLine(Engine.T("Ahora haz el Build: FastSeed build", "Now build: FastSeed build"));
                    break;
                }
                case "build":
                    Engine.BuildMods();
                    break;
                case "mods":
                {
                    var i = 0;
                    foreach (var m in Engine.ListMods())
                        Console.WriteLine((m.Enabled ? $"{++i,3}. " : "  -  ") + m.Name + (m.Title != m.Name ? $"  ({m.Title})" : ""));
                    break;
                }
                case "play":
                    Engine.LaunchGame();
                    break;
                case "check":
                    if (positional.Count < 2)
                        throw new UserError(Engine.T("Falta el servidor. Uso: FastSeed check archipelago.gg:38281 [--slot=Nombre]", "Missing server. Usage: FastSeed check archipelago.gg:38281 [--slot=Name]"));
                    var (ok, message) = Engine.CheckAgainstServer(positional[1], args.FirstOrDefault(a => a.StartsWith("--slot="))?.Substring(7)).GetAwaiter().GetResult();
                    Console.WriteLine(message);
                    return ok ? 0 : 3;
                case "remove":
                    Engine.Remove();
                    break;
                case "status":
                    Console.WriteLine($"OpenKH:  {Engine.OpenKhRoot}");
                    Console.WriteLine(Engine.T("Datos:   ", "Data:    ") + Engine.DataDir);
                    Console.WriteLine($"Mod:     {Engine.ModDir}");
                    Console.WriteLine(Engine.T("Estado:  ", "Status:  ") + Engine.StatusText());
                    break;
                default:
                    throw new UserError(Engine.T("Comando desconocido: ", "Unknown command: ") + command);
            }
            return 0;
        }
        catch (UserError e)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine();
            Console.WriteLine(e.Message);
            Console.ResetColor();
            return 2;
        }
        catch (Exception e)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine();
            Console.WriteLine("ERROR: " + e);
            Console.ResetColor();
            return 1;
        }
    }
}
