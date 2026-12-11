namespace NoMixup.Router;

// Quel contexte Claude a ouvert le lien ?
//  1. L'environnement : le lanceur donne a chaque contexte son CLAUDE_CONFIG_DIR, que
//     Claude Desktop transmet au programme qui ouvre ses liens. Aucun autre processus
//     n'est examine.
//  2. Sinon, les processus parents : l'instance claude.exe du paquet Claude Desktop, et
//     le --user-data-dir de sa ligne de commande (NtQueryInformationProcess, sans WMI).
static unsafe partial class Router
{
    static (Ctx? ctx, string how) FindCallerContext(List<Ctx> contexts)
    {
        Ctx? fromEnv = FromEnvironment(contexts);
        if (fromEnv != null) return (fromEnv, "environnement");
        return (FromProcessTree(contexts), "processus");
    }

    static Ctx? FromEnvironment(List<Ctx> contexts)
    {
        string? dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        string wanted = NormalizeDir(dir);
        return contexts.Find(c => c.ClaudeConfigDir.Length > 0 &&
                                  string.Equals(NormalizeDir(c.ClaudeConfigDir), wanted, StringComparison.OrdinalIgnoreCase));
    }

    static string NormalizeDir(string dir)
    {
        try { return Path.GetFullPath(dir.Trim()).TrimEnd('\\', '/'); }
        catch { return dir.Trim().TrimEnd('\\', '/'); }
    }

    static Ctx? FromProcessTree(List<Ctx> contexts)
    {
        Dictionary<int, int> parentOf = SnapshotParents();
        int pid = Environment.ProcessId;
        for (int depth = 0; depth < 12; depth++)
        {
            if (!parentOf.TryGetValue(pid, out int ppid) || ppid == 0 || ppid == pid) break;
            pid = ppid;
            string? image = ImagePath(pid);
            if (image == null) continue;
            if (!image.EndsWith("\\claude.exe", StringComparison.OrdinalIgnoreCase) ||
                image.IndexOf("\\WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase) < 0) continue;

            // Instance Claude Desktop trouvee : son profil dit le contexte
            string cmd = CommandLine(pid) ?? "";
            foreach (Ctx c in contexts)
                if (c.ProfileDir.Length > 0 && cmd.Contains(c.ProfileDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return c;
            return contexts.Find(c => c.ProfileDir.Length == 0);   // profil par defaut
        }
        return null;
    }

    static Dictionary<int, int> SnapshotParents()
    {
        var map = new Dictionary<int, int>();
        nint snap = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPPROCESS, 0);
        if (snap == 0 || snap == -1) return map;
        try
        {
            Native.PROCESSENTRY32W e = default;
            e.dwSize = (uint)sizeof(Native.PROCESSENTRY32W);
            for (int ok = Native.Process32FirstW(snap, &e); ok != 0; ok = Native.Process32NextW(snap, &e))
                map[(int)e.th32ProcessID] = (int)e.th32ParentProcessID;
        }
        finally { Native.CloseHandle(snap); }
        return map;
    }

    static string? ImagePath(int pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0) return null;
        try
        {
            char* buffer = stackalloc char[1024];
            int size = 1024;
            return Native.QueryFullProcessImageNameW(h, 0, buffer, &size) != 0 ? new string(buffer, 0, size) : null;
        }
        finally { Native.CloseHandle(h); }
    }

    static string? CommandLine(int pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0) return null;
        try
        {
            int length = 0;
            Native.NtQueryInformationProcess(h, Native.ProcessCommandLineInformation, null, 0, &length);
            if (length <= 0 || length > 1 << 20) return null;
            byte[] managed = new byte[length];
            fixed (byte* p = managed)
            {
                if (Native.NtQueryInformationProcess(h, Native.ProcessCommandLineInformation, p, length, &length) != 0) return null;
                // UNICODE_STRING : Length (octets), MaximumLength, puis le pointeur, aligne.
                ushort bytes = *(ushort*)p;
                char* text = *(char**)(p + IntPtr.Size);
                return text == null ? null : new string(text, 0, bytes / 2);
            }
        }
        finally { Native.CloseHandle(h); }
    }
}
