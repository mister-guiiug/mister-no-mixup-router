// ContextLinkRouter : navigateur par defaut "aiguilleur" pour les contextes Claude.
//
//  http(s)   : si le lien vient d'un contexte Claude Desktop (voir CallerContext.cs), il
//              est ouvert dans le conteneur Firefox du contexte (firefoxContainer dans
//              contexts.json). Sinon il est passe tel quel au navigateur reel ("browser").
//  claude:// : confie a l'instance Claude Desktop du contexte qui a lance la connexion il y
//              a moins de 10 min, sinon une boite demande le contexte (ClaudeLinks.cs).
//  autre     : (fichiers .html...) passe tel quel au navigateur reel.
//  --install, --uninstall, --status, --version : voir Commands.cs.
//
//  "firefoxProtocol" choisit l'extension Firefox qui recoit le lien :
//    ext+claudectx (No Mix-up, https://github.com/mister-guiiug/mister-no-mixup) : liens
//      signes (HMAC-SHA256, valables 2 min, voir Signing.cs).
//    ext+container (defaut, "Open external links in a container") : liens non signes.
//
//  Hote native messaging "claude_contexts" : voir NativeHost.cs.
//
// Dossier de configuration (contexts.json, state\) :
//   NOMIXUP_HOME s'il est defini ; sinon le dossier de l'exe s'il contient contexts.json
//   (mode portable) ; sinon %LOCALAPPDATA%\NoMixup.
// Journal : state\router.log (schema, hote et chemin seulement, jamais les parametres).
// Test sans rien ouvrir : variable d'environnement CONTEXT_ROUTER_DRYRUN=1.
using System.Diagnostics;
using System.Text;

namespace NoMixup.Router;

static partial class Router
{
    internal const string ExtensionId = "mister-no-mixup@mister-guiiug";
    internal const string NativeHostName = "claude_contexts";
    static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(10);

    internal static string ExePath = "", ExeDir = "", Root = "", RootMode = "";
    internal static string StateDir = "", LogPath = "", MarkerPath = "", KeyPath = "";
    internal static bool DryRun;

    [STAThread]
    static int Main(string[] args)
    {
        ExePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ContextLinkRouter.exe");
        ExeDir = Path.GetDirectoryName(ExePath) ?? AppContext.BaseDirectory;
        ResolveRoot();
        DryRun = Environment.GetEnvironmentVariable("CONTEXT_ROUTER_DRYRUN") == "1";

        if (args.Length > 0 && (args[0].StartsWith("--", StringComparison.Ordinal) || args[0] is "-h" or "/?"))
            return Commands.Run(args);

        // Lance par Firefox comme hote native messaging : args = (manifeste, id extension)
        if (args.Length >= 1 && (args[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                                 Array.IndexOf(args, ExtensionId) >= 0))
            return NativeHost.Run();

        return RouteLink(args.Length > 0 ? args[0].Trim() : "");
    }

    static void ResolveRoot()
    {
        string? home = Environment.GetEnvironmentVariable("NOMIXUP_HOME");
        if (!string.IsNullOrWhiteSpace(home)) { Root = Path.GetFullPath(home); RootMode = "NOMIXUP_HOME"; }
        else if (File.Exists(Path.Combine(ExeDir, "contexts.json"))) { Root = ExeDir; RootMode = "portable"; }
        else { Root = Path.Combine(LocalAppData(), "NoMixup"); RootMode = "utilisateur"; }
        StateDir = Path.Combine(Root, "state");
        LogPath = Path.Combine(StateDir, "router.log");
        MarkerPath = Path.Combine(StateDir, "pending-login.txt");
        KeyPath = Path.Combine(StateDir, "router.key");
    }

    internal static string LocalAppData() =>
        Environment.GetEnvironmentVariable("LOCALAPPDATA") is { Length: > 0 } v
            ? v : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    internal static string RoamingAppData() =>
        Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } v
            ? v : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    // ---------- aiguillage ----------
    static int RouteLink(string arg)
    {
        string browser = Config.DefaultBrowser();
        try
        {
            Config cfg = Config.Load();
            browser = cfg.Browser;

            if (arg.StartsWith("claude://", StringComparison.OrdinalIgnoreCase))
                return HandleClaude(cfg, arg);

            if (arg.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var (ctx, how) = FindCallerContext(cfg.Contexts);
                if (ctx == null) { Log("pass   " + Safe(arg)); return OpenBrowser(browser, arg); }

                if (IsLoginUrl(arg)) WriteMarker(ctx.Alias);
                if (ctx.Container.Length == 0)
                {
                    Log("ctx    " + ctx.Alias + " (" + how + ", sans conteneur) " + Safe(arg));
                    return OpenBrowser(browser, arg);
                }
                Log("ctx    " + ctx.Alias + " (" + how + ") -> conteneur " + ctx.Container + " (" + cfg.FirefoxProtocol + ") " + Safe(arg));
                return OpenBrowser(browser, ContainerLink(cfg, ctx.Container, arg));
            }

            // Fichier local, argument vide... : navigateur reel, sans transformation
            Log("other  " + (arg.Length == 0 ? "(vide)" : "fichier/autre"));
            return OpenBrowser(browser, arg);
        }
        catch (Exception e)
        {
            Log("ERREUR " + e.GetType().Name + ": " + e.Message);
            // En dernier recours, ne jamais perdre le lien
            if (arg.Length > 0 && !arg.StartsWith("claude://", StringComparison.OrdinalIgnoreCase))
                return OpenBrowser(browser, arg);
            return 1;
        }
    }

    static string ContainerLink(Config cfg, string container, string url)
    {
        string link = "name=" + Uri.EscapeDataString(container) + "&url=" + Uri.EscapeDataString(url);
        if (cfg.FirefoxProtocol != "ext+claudectx") return "ext+container:" + link;
        string ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        return "ext+claudectx:" + link + "&ts=" + ts + "&sig=" + Sign(container, url, ts);
    }

    static int OpenBrowser(string browser, string target)
    {
        if (DryRun) { WriteDryRun(target); return 0; }
        var psi = new ProcessStartInfo(browser) { UseShellExecute = false };
        if (target.Length > 0) { psi.ArgumentList.Add("-osint"); psi.ArgumentList.Add("-url"); psi.ArgumentList.Add(target); }
        Process.Start(psi);
        return 0;
    }

    // Pour les tests : la derniere action construite, jamais journalisee.
    internal static void WriteDryRun(string text)
    {
        Directory.CreateDirectory(StateDir);
        File.WriteAllText(Path.Combine(StateDir, "dryrun-last.txt"), text);
    }

    // ---------- connexion en cours ----------
    static bool IsLoginUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? u)) return false;
        string host = u.Host.ToLowerInvariant();
        if (host == "claude.ai" && u.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase)) return true;
        return host == "api.workos.com" || host.EndsWith(".workos.com", StringComparison.Ordinal);
    }

    static void WriteMarker(string alias)
    {
        Directory.CreateDirectory(StateDir);
        File.WriteAllText(MarkerPath, alias + "\n" + DateTime.UtcNow.Ticks);
    }

    static string? ReadMarker()
    {
        if (!File.Exists(MarkerPath)) return null;
        string[] lines = File.ReadAllLines(MarkerPath);
        if (!DryRun) File.Delete(MarkerPath);   // un lien de connexion ne sert qu'une fois
        if (lines.Length < 2 || !long.TryParse(lines[1], out long ticks)) return null;
        if (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > LoginWindow) return null;
        return lines[0].Trim();
    }

    // ---------- journal ----------
    static string Safe(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? u) ? u.Scheme + "://" + u.Host + u.AbsolutePath : "(lien)";

    internal static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(StateDir);
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1024 * 1024) File.Delete(LogPath);
            File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + (DryRun ? " [dry] " : " ") + line + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }
}
