// ContextLinkRouter : navigateur par defaut "aiguilleur" pour les contextes Claude.
//
//  http(s)  : si le lien vient d'une instance Claude Desktop (ou d'un de ses processus
//             enfants), il est ouvert dans le conteneur Firefox du contexte
//             (firefoxContainer dans contexts.json).
//             Sinon il est passe tel quel au navigateur reel (champ "browser").
//  claude:// : si une connexion a ete lancee depuis un contexte il y a moins de 10 min,
//             le lien est confie a Launch-ClaudeContext.ps1, sinon a
//             Complete-ClaudeSignIn.ps1 ; scripts du lanceur multi-contexte, a poser
//             a cote de l'exe (absents : le lien est refuse et journalise).
//  autre    : (fichiers .html...) passe tel quel au navigateur reel.
//
//  "firefoxProtocol" dans contexts.json choisit l'extension Firefox qui recoit le lien :
//    ext+claudectx (No Mix-up, https://github.com/mister-guiiug/mister-no-mixup) : liens
//      signes (HMAC-SHA256, cle state\router.key, valable 2 min) ; l'extension n'ouvre
//      sans confirmation que les liens signes vers un conteneur de contexte.
//    ext+container (defaut, "Open external links in a container") : liens non signes.
//
//  Hote native messaging "claude_contexts" : lance par Firefox avec (manifeste.json,
//  id extension), il repond a {cmd:"contexts"} et {cmd:"verify", name, url, ts, sig}.
//
// Journal : state\router.log (schema, hote et chemin seulement, jamais les parametres).
// Test sans rien ouvrir : variable d'environnement CONTEXT_ROUTER_DRYRUN=1.
//
// Compile : build.ps1 (csc du .NET Framework 4.x, present dans Windows).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

static class ContextLinkRouter
{
    const string DefaultBrowser = @"C:\Program Files\Mozilla Firefox\firefox.exe";
    static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(10);

    // Extension autorisee a lancer l'hote natif (le manifeste de Register-NativeHost.ps1 aussi).
    static readonly string[] ExtensionIds = { "mister-no-mixup@mister-guiiug" };
    const int SignatureValiditySeconds = 120;

    static string Root, StateDir, LogPath, MarkerPath, KeyPath;
    static string FirefoxProtocol = "ext+container";
    static bool DryRun;

    class Ctx { public string Alias, ProfileDir, Container, Color, Icon; }

    [STAThread]
    static int Main(string[] args)
    {
        Root = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        StateDir = Path.Combine(Root, "state");
        LogPath = Path.Combine(StateDir, "router.log");
        MarkerPath = Path.Combine(StateDir, "pending-login.txt");
        KeyPath = Path.Combine(StateDir, "router.key");
        DryRun = Environment.GetEnvironmentVariable("CONTEXT_ROUTER_DRYRUN") == "1";
        string browser = DefaultBrowser;

        // Lance par Firefox comme hote native messaging : args = (manifeste, id extension)
        if (args.Length >= 1 && (args[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                                 Array.Exists(args, a => Array.IndexOf(ExtensionIds, a) >= 0)))
            return RunNativeHost();

        try
        {
            List<Ctx> contexts;
            LoadConfig(out contexts, ref browser);
            string arg = args.Length > 0 ? args[0].Trim() : "";

            if (arg.StartsWith("claude://", StringComparison.OrdinalIgnoreCase))
                return HandleClaude(arg);

            if (arg.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Ctx ctx = FindCallerContext(contexts);
                if (ctx == null) { Log("pass   " + Safe(arg)); return OpenBrowser(browser, arg); }

                if (IsLoginUrl(arg)) WriteMarker(ctx.Alias);
                if (string.IsNullOrEmpty(ctx.Container))
                {
                    Log("ctx    " + ctx.Alias + " (sans conteneur) " + Safe(arg));
                    return OpenBrowser(browser, arg);
                }
                Log("ctx    " + ctx.Alias + " -> conteneur " + ctx.Container + " (" + FirefoxProtocol + ") " + Safe(arg));
                return OpenBrowser(browser, ContainerLink(ctx.Container, arg));
            }

            // Fichier local, argument vide... : navigateur reel, sans transformation
            Log("other  " + (arg.Length == 0 ? "(vide)" : "fichier/autre"));
            return OpenBrowser(browser, arg);
        }
        catch (Exception e)
        {
            Log("ERREUR " + e.GetType().Name + ": " + e.Message);
            // En dernier recours, ne jamais perdre le lien
            if (args.Length > 0 && !args[0].StartsWith("claude://", StringComparison.OrdinalIgnoreCase))
                return OpenBrowser(browser, args[0]);
            return 1;
        }
    }

    // ---------- claude:// ----------
    static int HandleClaude(string url)
    {
        if (url.IndexOf('"') >= 0 || url.IndexOf(' ') >= 0) { Log("claude lien refuse (caracteres)"); return 1; }
        string alias = ReadMarker();
        if (alias != null)
        {
            Log("claude -> " + alias + " (connexion en cours) " + Safe(url));
            return RunScript("Launch-ClaudeContext.ps1", "-Name \"" + alias + "\" -Url \"" + url + "\"");
        }
        Log("claude -> choix manuel " + Safe(url));
        return RunScript("Complete-ClaudeSignIn.ps1", "-Url \"" + url + "\"");
    }

    static int RunScript(string script, string scriptArgs)
    {
        if (!File.Exists(Path.Combine(Root, script))) { Log("claude script absent : " + script); return 1; }
        if (DryRun) return 0;
        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                                    @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" +
                        Path.Combine(Root, script) + "\" " + scriptArgs,
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Root
        };
        Process.Start(psi);
        return 0;
    }

    // ---------- navigateur reel ----------
    static string ContainerLink(string container, string url)
    {
        string link = "name=" + Uri.EscapeDataString(container) + "&url=" + Uri.EscapeDataString(url);
        if (FirefoxProtocol != "ext+claudectx") return "ext+container:" + link;
        string ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        return "ext+claudectx:" + link + "&ts=" + ts + "&sig=" + Sign(container, url, ts);
    }

    static int OpenBrowser(string browser, string target)
    {
        if (DryRun)
        {   // pour les tests : le dernier lien construit, jamais journalise
            Directory.CreateDirectory(StateDir);
            File.WriteAllText(Path.Combine(StateDir, "dryrun-last.txt"), target);
            return 0;
        }
        target = target.Replace("\"", "%22");
        var psi = new ProcessStartInfo { FileName = browser, UseShellExecute = false };
        psi.Arguments = target.Length == 0 ? "" : "-osint -url \"" + target + "\"";
        Process.Start(psi);
        return 0;
    }

    // ---------- connexion en cours ----------
    static bool IsLoginUrl(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
        string host = u.Host.ToLowerInvariant();
        if (host == "claude.ai" && u.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase)) return true;
        return host == "api.workos.com" || host.EndsWith(".workos.com");
    }

    static void WriteMarker(string alias)
    {
        Directory.CreateDirectory(StateDir);
        File.WriteAllText(MarkerPath, alias + "\n" + DateTime.UtcNow.Ticks);
    }

    static string ReadMarker()
    {
        if (!File.Exists(MarkerPath)) return null;
        string[] lines = File.ReadAllLines(MarkerPath);
        if (!DryRun) File.Delete(MarkerPath);   // un lien de connexion ne sert qu'une fois
        long ticks;
        if (lines.Length < 2 || !long.TryParse(lines[1], out ticks)) return null;
        if (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > LoginWindow) return null;
        return lines[0].Trim();
    }

    // ---------- quel contexte a ouvert le lien ? ----------
    static Ctx FindCallerContext(List<Ctx> contexts)
    {
        Dictionary<int, int> parentOf = SnapshotParents();
        int pid = Process.GetCurrentProcess().Id;
        for (int depth = 0; depth < 12; depth++)
        {
            int ppid;
            if (!parentOf.TryGetValue(pid, out ppid) || ppid == 0 || ppid == pid) break;
            pid = ppid;
            string image = ImagePath(pid);
            if (image == null) continue;
            if (!image.EndsWith("\\claude.exe", StringComparison.OrdinalIgnoreCase) ||
                image.IndexOf("\\WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase) < 0) continue;

            // Instance Claude Desktop trouvee : son profil dit le contexte
            string cmd = CommandLine(pid) ?? "";
            foreach (Ctx c in contexts)
                if (!string.IsNullOrEmpty(c.ProfileDir) &&
                    cmd.IndexOf(c.ProfileDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) >= 0) return c;
            foreach (Ctx c in contexts)
                if (string.IsNullOrEmpty(c.ProfileDir)) return c;   // profil par defaut
            return null;
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder name, ref int size);

    static Dictionary<int, int> SnapshotParents()
    {
        var map = new Dictionary<int, int>();
        IntPtr snap = CreateToolhelp32Snapshot(0x2 /* TH32CS_SNAPPROCESS */, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
        try
        {
            var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
            for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                map[(int)e.th32ProcessID] = (int)e.th32ParentProcessID;
        }
        finally { CloseHandle(snap); }
        return map;
    }

    static string ImagePath(int pid)
    {
        IntPtr h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    static string CommandLine(int pid)
    {
        using (var s = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId=" + pid))
            foreach (ManagementObject o in s.Get()) return o["CommandLine"] as string;
        return null;
    }

    // ---------- hote native messaging (extension Firefox No Mix-up) ----------
    static int RunNativeHost()
    {
        var ser = new JavaScriptSerializer();
        Stream stdout = Console.OpenStandardOutput();
        try
        {
            Stream stdin = Console.OpenStandardInput();
            byte[] lenBuf = ReadExact(stdin, 4);
            if (lenBuf == null) return 0;
            int len = BitConverter.ToInt32(lenBuf, 0);
            if (len <= 0 || len > 1024 * 1024) throw new InvalidDataException("taille de message invalide");
            var req = ser.DeserializeObject(Encoding.UTF8.GetString(ReadExact(stdin, len))) as Dictionary<string, object>;
            if (req == null) throw new InvalidDataException("message JSON invalide");
            WriteNative(stdout, ser, HandleNative(req));
            return 0;
        }
        catch (Exception e)
        {
            Log("native ERREUR " + e.GetType().Name + ": " + e.Message);
            try { WriteNative(stdout, ser, new Dictionary<string, object> { { "ok", false }, { "error", e.Message } }); } catch { }
            return 1;
        }
    }

    static object HandleNative(Dictionary<string, object> req)
    {
        string browser = DefaultBrowser;
        List<Ctx> contexts;
        LoadConfig(out contexts, ref browser);
        string cmd = Str(req, "cmd");
        if (cmd == "contexts")
        {
            var list = new List<object>();
            foreach (Ctx c in contexts)
                if (!string.IsNullOrEmpty(c.Container))
                    list.Add(new Dictionary<string, object> {
                        { "alias", c.Alias }, { "container", c.Container }, { "color", c.Color }, { "icon", c.Icon } });
            Log("native contexts (" + list.Count + ")");
            return new Dictionary<string, object> { { "ok", true }, { "contexts", list } };
        }
        if (cmd == "verify")
        {
            string name = Str(req, "name");
            bool known = contexts.Exists(c => !string.IsNullOrEmpty(c.Container) && c.Container == name);
            bool ok = known && Verify(name, Str(req, "url"), Str(req, "ts"), Str(req, "sig"));
            Log("native verify " + name + " -> " + (ok ? "ok" : known ? "signature refusee" : "conteneur inconnu"));
            return new Dictionary<string, object> { { "ok", ok } };
        }
        return new Dictionary<string, object> { { "ok", false }, { "error", "commande inconnue" } };
    }

    static byte[] ReadExact(Stream s, int n)
    {
        var buf = new byte[n]; int read = 0;
        while (read < n) { int r = s.Read(buf, read, n - read); if (r <= 0) return null; read += r; }
        return buf;
    }

    static void WriteNative(Stream s, JavaScriptSerializer ser, object msg)
    {
        byte[] body = Encoding.UTF8.GetBytes(ser.Serialize(msg));
        s.Write(BitConverter.GetBytes(body.Length), 0, 4);
        s.Write(body, 0, body.Length);
        s.Flush();
    }

    // ---------- signature des liens ----------
    static string Sign(string container, string url, string ts)
    {
        using (var h = new HMACSHA256(GetOrCreateKey()))
        {
            byte[] mac = h.ComputeHash(Encoding.UTF8.GetBytes(container + "\n" + url + "\n" + ts));
            var sb = new StringBuilder(mac.Length * 2);
            foreach (byte x in mac) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }

    static bool Verify(string container, string url, string ts, string sig)
    {
        long t;
        if (string.IsNullOrEmpty(sig) || !long.TryParse(ts, out t)) return false;
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - t) > SignatureValiditySeconds) return false;
        string expected = Sign(container, url, ts);
        if (expected.Length != sig.Length) return false;
        int diff = 0;   // comparaison a temps constant
        for (int i = 0; i < expected.Length; i++) diff |= expected[i] ^ char.ToLowerInvariant(sig[i]);
        return diff == 0;
    }

    static byte[] GetOrCreateKey()
    {
        if (File.Exists(KeyPath)) return File.ReadAllBytes(KeyPath);
        Directory.CreateDirectory(StateDir);
        var key = new byte[32];
        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(key);
        // Cle lisible par l'utilisateur courant seulement
        var sec = new FileSecurity();
        sec.SetAccessRuleProtection(true, false);
        sec.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.FullControl, AccessControlType.Allow));
        using (var f = File.Create(KeyPath, 4096, FileOptions.None, sec)) f.Write(key, 0, key.Length);
        return key;
    }

    // ---------- config ----------
    static void LoadConfig(out List<Ctx> contexts, ref string browser)
    {
        contexts = new List<Ctx>();
        string json = File.ReadAllText(Path.Combine(Root, "contexts.json"), Encoding.UTF8);
        var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        object b;
        if (root.TryGetValue("browser", out b) && b is string && File.Exists((string)b)) browser = (string)b;
        object fp;
        if (root.TryGetValue("firefoxProtocol", out fp) && fp is string && (string)fp != "") FirefoxProtocol = (string)fp;
        object list;
        if (!root.TryGetValue("contexts", out list)) return;
        foreach (object o in (IEnumerable)list)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) continue;
            contexts.Add(new Ctx { Alias = Str(d, "alias"), ProfileDir = Str(d, "profileDir"), Container = Str(d, "firefoxContainer"),
                                   Color = Str(d, "firefoxColor"), Icon = Str(d, "firefoxIcon") });
        }
    }
    static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }

    // ---------- journal ----------
    static string Safe(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) ? u.Scheme + "://" + u.Host + u.AbsolutePath : "(lien)";
    }
    static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(StateDir);
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1024 * 1024) File.Delete(LogPath);
            File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + (DryRun ? " [dry] " : " ") + line + Environment.NewLine);
        }
        catch { }
    }
}
