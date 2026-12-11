using System.Text;
using System.Text.Json;

namespace NoMixup.Router;

sealed class Ctx
{
    public string Alias = "", ProfileDir = "", WorkDir = "", ClaudeConfigDir = "", Container = "", Color = "", Icon = "";
}

// contexts.json, lu avec JsonDocument (sans reflexion : compatible NativeAOT).
sealed class Config
{
    public string Browser = DefaultBrowser();
    public string FirefoxProtocol = "ext+container";
    public string ClaudeExe = DefaultClaudeExe();
    public List<Ctx> Contexts = new();

    public static string FilePath => Path.Combine(Router.Root, "contexts.json");

    static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static Config Load()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(FilePath, Encoding.UTF8), Options);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("contexts.json : objet JSON attendu");

        var cfg = new Config();
        string browser = Str(root, "browser");
        if (browser.Length > 0 && File.Exists(browser)) cfg.Browser = browser;
        string protocol = Str(root, "firefoxProtocol");
        if (protocol.Length > 0) cfg.FirefoxProtocol = protocol;
        string claude = Str(root, "claudeExe");
        if (claude.Length > 0) cfg.ClaudeExe = claude;

        if (root.TryGetProperty("contexts", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            foreach (JsonElement c in list.EnumerateArray())
            {
                if (c.ValueKind != JsonValueKind.Object) continue;
                cfg.Contexts.Add(new Ctx
                {
                    Alias = Str(c, "alias"), ProfileDir = Str(c, "profileDir"), WorkDir = Str(c, "workDir"),
                    ClaudeConfigDir = Str(c, "claudeConfigDir"), Container = Str(c, "firefoxContainer"),
                    Color = Str(c, "firefoxColor"), Icon = Str(c, "firefoxIcon"),
                });
            }
        return cfg;
    }

    internal static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    public static string DefaultBrowser()
    {
        foreach (string? dir in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            string exe = Path.Combine(dir, "Mozilla Firefox", "firefox.exe");
            if (File.Exists(exe)) return exe;
        }
        return @"C:\Program Files\Mozilla Firefox\firefox.exe";
    }

    // Alias d'execution de Claude Desktop (paquet MSIX).
    static string DefaultClaudeExe() => Path.Combine(Router.LocalAppData(), "Microsoft", "WindowsApps", "claude-desktop.exe");
}
