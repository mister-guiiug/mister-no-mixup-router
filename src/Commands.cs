using System.Diagnostics;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace NoMixup.Router;

// Commandes en ligne, sans PowerShell : tout se passe dans HKCU et le profil de
// l'utilisateur, sans droits admin. Codes de sortie : 0 ok, 1 probleme, 2 usage.
//   --install [--quiet]    declare le navigateur et l'hote natif, cree contexts.json
//   --uninstall [--quiet]  retire les deux (contexts.json et la cle restent)
//   --status               diagnostic complet
//   --version
// --quiet : sans ouvrir Applications par defaut (deploiement silencieux).
static class Commands
{
    const string ProgIdUrl = "ContextLinkRouterURL";
    const string ProgIdHtml = "ContextLinkRouterHTML";
    const string ClientName = "ContextLinkRouter";

    // Racine "Software" de HKCU. NOMIXUP_TEST_REGISTRY la deplace : pour les tests seulement.
    static string Soft => Environment.GetEnvironmentVariable("NOMIXUP_TEST_REGISTRY") is { Length: > 0 } t ? t : "Software";
    static string ClientKey => Soft + @"\Clients\StartMenuInternet\" + ClientName;
    static string NativeKey => Soft + @"\Mozilla\NativeMessagingHosts\" + Router.NativeHostName;
    static string ManifestPath => Path.Combine(Router.Root, "native-host", Router.NativeHostName + ".json");

    public static int Run(string[] args)
    {
        PrepareConsole();
        bool quiet = Array.IndexOf(args, "--quiet") >= 0;
        try
        {
            switch (args[0])
            {
                case "--install": return Install(quiet);
                case "--uninstall": return Uninstall(quiet);
                case "--status": return Status();
                case "--version": Console.WriteLine("ContextLinkRouter " + Version()); return 0;
                case "--help": case "-h": case "/?": Usage(); return 0;
                default: Usage(); return 2;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("Erreur : " + e.Message);
            Router.Log("commande " + args[0] + " ERREUR " + e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }

    static void Usage()
    {
        Console.WriteLine("ContextLinkRouter " + Version() + " - No Mix-up Router");
        Console.WriteLine("  --install [--quiet]    declare le navigateur et l'hote natif Firefox (utilisateur courant)");
        Console.WriteLine("  --uninstall [--quiet]  les retire ; contexts.json et la cle restent");
        Console.WriteLine("  --status               diagnostic");
        Console.WriteLine("  --version");
        Console.WriteLine("Configuration : " + Router.Root);
    }

    internal static string Version() =>
        typeof(Commands).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";

    // Un exe "fenetre" n'a pas de console : il se rattache a celle qui l'a lance, sauf si
    // sa sortie est deja redirigee (tube, fichier).
    static void PrepareConsole()
    {
        nint handle = Native.GetStdHandle(-11);
        if (handle == 0 || handle == -1) Native.AttachConsole(-1);
    }

    // ---------- installation ----------
    static int Install(bool quiet)
    {
        Directory.CreateDirectory(Router.Root);
        bool created = false;
        if (!File.Exists(Config.FilePath))
        {
            File.WriteAllBytes(Config.FilePath, TemplateConfig());
            created = true;
        }
        string manifest = WriteNativeManifest();

        string open = "\"" + Router.ExePath + "\" \"%1\"";
        string icon = "\"" + Router.ExePath + "\",0";
        foreach (var (progId, label) in new[] { (ProgIdUrl, "ContextLinkRouter URL"), (ProgIdHtml, "ContextLinkRouter HTML") })
        {
            string key = Soft + @"\Classes\" + progId;
            Set(key, "", label);
            Set(key, "FriendlyTypeName", label);
            if (progId == ProgIdUrl) Set(key, "URL Protocol", "");
            Set(key + @"\DefaultIcon", "", icon);
            Set(key + @"\shell\open\command", "", open);
        }

        Set(ClientKey, "", ClientName);
        Set(ClientKey + @"\DefaultIcon", "", icon);
        Set(ClientKey + @"\shell\open\command", "", "\"" + Router.ExePath + "\"");
        Set(ClientKey + @"\Capabilities", "ApplicationName", ClientName);
        Set(ClientKey + @"\Capabilities", "ApplicationDescription", "Ouvre les liens des contextes Claude dans le bon conteneur Firefox");
        Set(ClientKey + @"\Capabilities", "ApplicationIcon", icon);
        Set(ClientKey + @"\Capabilities\URLAssociations", "http", ProgIdUrl);
        Set(ClientKey + @"\Capabilities\URLAssociations", "https", ProgIdUrl);
        Set(ClientKey + @"\Capabilities\FileAssociations", ".htm", ProgIdHtml);
        Set(ClientKey + @"\Capabilities\FileAssociations", ".html", ProgIdHtml);
        Set(ClientKey + @"\Capabilities\StartMenu", "StartMenuInternet", ClientName);
        Set(Soft + @"\RegisteredApplications", ClientName, ClientKey + @"\Capabilities");
        Set(NativeKey, "", manifest);
        Native.SHChangeNotify(Native.SHCNE_ASSOCCHANGED, 0, 0, 0);

        Router.Log("install " + Router.ExePath);
        Console.WriteLine("ContextLinkRouter est declare comme navigateur et comme hote natif Firefox.");
        Console.WriteLine("  exe           : " + Router.ExePath);
        Console.WriteLine("  configuration : " + Config.FilePath + (created ? " (creee : declarer les contextes)" : ""));
        Console.WriteLine("Reste a choisir ContextLinkRouter comme navigateur web dans Applications par defaut,");
        Console.WriteLine("puis a redemarrer Firefox. Verification : ContextLinkRouter.exe --status");
        if (!quiet) OpenDefaultApps();
        return 0;
    }

    static int Uninstall(bool quiet)
    {
        using (RegistryKey hkcu = Registry.CurrentUser)
        {
            foreach (string key in new[] { ClientKey, Soft + @"\Classes\" + ProgIdUrl, Soft + @"\Classes\" + ProgIdHtml, NativeKey })
                hkcu.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            using RegistryKey? apps = hkcu.OpenSubKey(Soft + @"\RegisteredApplications", writable: true);
            apps?.DeleteValue(ClientName, throwOnMissingValue: false);
        }
        if (File.Exists(ManifestPath)) File.Delete(ManifestPath);
        string dir = Path.GetDirectoryName(ManifestPath)!;
        if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        Native.SHChangeNotify(Native.SHCNE_ASSOCCHANGED, 0, 0, 0);

        Router.Log("uninstall " + Router.ExePath);
        Console.WriteLine("ContextLinkRouter retire (navigateur et hote natif).");
        Console.WriteLine("Conserves : " + Router.Root + " (contexts.json, cle de signature, journal).");
        Console.WriteLine("Dans Applications par defaut, remettre Firefox comme navigateur web.");
        if (!quiet) OpenDefaultApps();
        return 0;
    }

    static void OpenDefaultApps() =>
        Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true });

    static void Set(string key, string name, string value)
    {
        using RegistryKey k = Registry.CurrentUser.CreateSubKey(key, writable: true);
        k.SetValue(name, value, RegistryValueKind.String);
    }

    static string WriteNativeManifest()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);
        File.WriteAllBytes(ManifestPath, Json(w =>
        {
            w.WriteString("name", Router.NativeHostName);
            w.WriteString("description", "ContextLinkRouter : contextes Claude et verification des liens signes");
            w.WriteString("path", Router.ExePath);
            w.WriteString("type", "stdio");
            w.WriteStartArray("allowed_extensions");
            w.WriteStringValue(Router.ExtensionId);
            w.WriteEndArray();
        }));
        return ManifestPath;
    }

    static byte[] TemplateConfig() => Json(w =>
    {
        w.WriteString("browser", Config.DefaultBrowser());
        w.WriteString("firefoxProtocol", "ext+claudectx");
        w.WriteStartArray("contexts");
        w.WriteStartObject();
        w.WriteString("alias", "Personal");
        w.WriteString("profileDir", "");
        w.WriteEndObject();
        w.WriteEndArray();
    });

    static byte[] Json(Action<Utf8JsonWriter> body)
    {
        var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }
        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    // ---------- diagnostic ----------
    static int problems;

    static void Ok(string text) => Console.WriteLine("[ok] " + text);
    static void Info(string text) => Console.WriteLine("[--] " + text);
    static void Problem(string text) { problems++; Console.WriteLine("[!!] " + text); }

    static int Status()
    {
        problems = 0;
        Info("ContextLinkRouter " + Version() + " : " + Router.ExePath);
        Info("configuration (" + Router.RootMode + ") : " + Router.Root);

        Config? cfg = null;
        try
        {
            cfg = Config.Load();
            List<Ctx> withContainer = cfg.Contexts.FindAll(c => c.Container.Length > 0);
            string names = string.Join(", ", withContainer.ConvertAll(c => c.Alias + " -> " + c.Container));
            if (withContainer.Count > 0) Ok("contexts.json : " + cfg.Contexts.Count + " contexte(s), conteneurs " + names);
            else Problem("contexts.json : aucun contexte n'a de firefoxContainer");
            if (cfg.FirefoxProtocol == "ext+claudectx") Ok("firefoxProtocol ext+claudectx : liens signes pour No Mix-up");
            else Problem("firefoxProtocol vaut " + cfg.FirefoxProtocol + " : liens non signes (No Mix-up attend ext+claudectx)");
        }
        catch (FileNotFoundException) { Problem("contexts.json absent : " + Config.FilePath + " (ContextLinkRouter.exe --install le cree)"); }
        catch (Exception e) { Problem("contexts.json illisible : " + e.Message); }

        CheckFirefox(cfg?.Browser ?? Config.DefaultBrowser());
        CheckKey();
        CheckRegistration();
        CheckDefaultBrowser();
        CheckNativeHost();
        CheckExtension();

        Console.WriteLine(problems == 0 ? "Tout est en place." : problems + " point(s) a corriger.");
        return problems == 0 ? 0 : 1;
    }

    static void CheckFirefox(string browser)
    {
        if (!File.Exists(browser)) { Problem("navigateur introuvable : " + browser); return; }
        var info = FileVersionInfo.GetVersionInfo(browser);
        if (!browser.EndsWith("firefox.exe", StringComparison.OrdinalIgnoreCase)) { Info("navigateur : " + browser); return; }
        if (info.ProductMajorPart >= 142) Ok("Firefox " + info.ProductVersion + " : " + browser);
        else Problem("Firefox " + info.ProductVersion + " : No Mix-up demande la version 142 ou plus");
    }

    static void CheckKey()
    {
        string state = Router.KeyState();
        if (state == "absente") { Info("cle de signature : creee au premier lien"); return; }
        if (state == "chiffree") Ok("cle de signature chiffree par DPAPI");
        else if (state == "en clair") Info("cle de signature en clair (ancienne) : chiffree au prochain lien");
        else Problem("cle de signature illisible pour cet utilisateur : " + Router.KeyPath);

        FileSecurity acl = new FileInfo(Router.KeyPath).GetAccessControl();
        var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier));
        bool onlyMe = acl.AreAccessRulesProtected && rules.Count == 1 &&
                      rules[0] is FileSystemAccessRule rule &&
                      rule.IdentityReference.Value == WindowsIdentity.GetCurrent().User!.Value;
        if (onlyMe) Ok("cle de signature lisible par cet utilisateur seulement");
        else Problem("cle de signature : droits trop larges sur " + Router.KeyPath);
    }

    static void CheckRegistration()
    {
        string? command = Read(Soft + @"\Classes\" + ProgIdUrl + @"\shell\open\command", "");
        if (command == null) Problem("non declare comme navigateur : ContextLinkRouter.exe --install");
        else if (command.Contains(Router.ExePath, StringComparison.OrdinalIgnoreCase)) Ok("declare comme navigateur");
        else Problem("declare comme navigateur, mais pour un autre exe : " + command);
    }

    static void CheckDefaultBrowser()
    {
        foreach (string scheme in new[] { "https", "http" })
        {
            string root = Soft + @"\Microsoft\Windows\Shell\Associations\UrlAssociations\" + scheme;
            string? progId = Read(root + @"\UserChoiceLatest", "ProgId") ?? Read(root + @"\UserChoice", "ProgId");
            if (progId == ProgIdUrl) Ok("navigateur par defaut pour " + scheme);
            else Problem("navigateur par defaut pour " + scheme + " : " + (progId ?? "aucun") +
                         " (choisir ContextLinkRouter dans Applications par defaut)");
        }
    }

    static void CheckNativeHost()
    {
        string? manifest = Read(NativeKey, "");
        string where = "HKCU";
        if (manifest == null && Soft == "Software")
        {
            using RegistryKey? machine = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Mozilla\NativeMessagingHosts\" + Router.NativeHostName);
            manifest = machine?.GetValue("") as string;
            where = "HKLM";
        }
        if (manifest == null) { Problem("hote natif " + Router.NativeHostName + " non declare : ContextLinkRouter.exe --install"); return; }
        if (!File.Exists(manifest)) { Problem("hote natif : manifeste introuvable (" + manifest + ")"); return; }
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
            string path = Config.Str(doc.RootElement, "path");
            bool allowed = doc.RootElement.TryGetProperty("allowed_extensions", out JsonElement ids) &&
                           ids.ValueKind == JsonValueKind.Array &&
                           ids.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.String && e.GetString() == Router.ExtensionId);
            if (!string.Equals(path, Router.ExePath, StringComparison.OrdinalIgnoreCase)) Problem("hote natif (" + where + ") pointe vers un autre exe : " + path);
            else if (!allowed) Problem("hote natif (" + where + ") : " + Router.ExtensionId + " absent de allowed_extensions");
            else Ok("hote natif " + Router.NativeHostName + " (" + where + ") : " + manifest);
        }
        catch (Exception e) { Problem("hote natif : manifeste illisible (" + e.Message + ")"); }
    }

    // L'extension dans les profils Firefox de l'utilisateur (profiles.ini, extensions.json).
    static void CheckExtension()
    {
        string firefox = Path.Combine(Router.RoamingAppData(), "Mozilla", "Firefox");
        string ini = Path.Combine(firefox, "profiles.ini");
        if (!File.Exists(ini)) { Problem("aucun profil Firefox (" + ini + ")"); return; }

        var profiles = new List<string>();
        bool relative = true;
        string? path = null;
        void Flush() { if (path != null) profiles.Add(relative ? Path.Combine(firefox, path.Replace('/', '\\')) : path); path = null; relative = true; }
        foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) Flush();
            else if (line.StartsWith("Path=", StringComparison.Ordinal)) path = line[5..];
            else if (line.StartsWith("IsRelative=", StringComparison.Ordinal)) relative = line[11..] == "1";
        }
        Flush();

        int found = 0;
        foreach (string profile in profiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string file = Path.Combine(profile, "extensions.json");
            if (!File.Exists(file)) continue;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (!doc.RootElement.TryGetProperty("addons", out JsonElement addons) || addons.ValueKind != JsonValueKind.Array) continue;
                foreach (JsonElement addon in addons.EnumerateArray())
                {
                    if (Config.Str(addon, "id") != Router.ExtensionId) continue;
                    found++;
                    bool active = addon.TryGetProperty("active", out JsonElement a) && a.ValueKind == JsonValueKind.True;
                    string name = Path.GetFileName(profile);
                    if (active) Ok("No Mix-up " + Config.Str(addon, "version") + " active dans le profil Firefox " + name);
                    else Problem("No Mix-up installee mais desactivee dans le profil Firefox " + name);
                }
            }
            catch { }
        }
        if (found == 0) Problem("No Mix-up n'est installee dans aucun profil Firefox");
    }

    static string? Read(string key, string name)
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) as string;
    }
}
