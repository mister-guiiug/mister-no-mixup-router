using System.Diagnostics;
using System.Text.RegularExpressions;

namespace NoMixup.Router;

// Liens claude:// (fin d'une connexion) : Windows les donne toujours au profil Claude
// Desktop par defaut. Le routeur les confie a l'instance du bon contexte :
//  - celui qui a ouvert une page de connexion il y a moins de 10 min (state\pending-login.txt) ;
//  - sinon celui que l'utilisateur choisit dans une boite de dialogue Windows.
// Claude Desktop est relance avec le --user-data-dir, le dossier de travail et le
// CLAUDE_CONFIG_DIR du contexte ; une instance deja ouverte recoit simplement le lien.
static unsafe partial class Router
{
    [GeneratedRegex("^claude://[^\"\\s]+$", RegexOptions.IgnoreCase)]
    private static partial Regex ClaudeUrl();

    static int HandleClaude(Config cfg, string url)
    {
        if (!ClaudeUrl().IsMatch(url)) { Log("claude lien refuse (caracteres)"); return 1; }

        string? alias = ReadMarker();
        Ctx? ctx = alias == null ? null : cfg.Contexts.Find(c => c.Alias == alias);
        if (ctx != null)
        {
            Log("claude -> " + ctx.Alias + " (connexion en cours) " + Safe(url));
            return LaunchClaude(cfg, ctx, url);
        }
        if (DryRun) { WriteDryRun("claude ? " + url); return 0; }

        Log("claude -> choix manuel " + Safe(url));
        ctx = ChooseContext(cfg.Contexts);
        if (ctx == null) { Log("claude annule"); return 0; }
        return LaunchClaude(cfg, ctx, url);
    }

    static int LaunchClaude(Config cfg, Ctx ctx, string url)
    {
        if (DryRun) { WriteDryRun("claude " + ctx.Alias + " " + url); return 0; }
        if (!File.Exists(cfg.ClaudeExe)) { Log("claude introuvable : " + cfg.ClaudeExe); return 1; }

        var psi = new ProcessStartInfo(cfg.ClaudeExe) { UseShellExecute = false };
        if (ctx.ProfileDir.Length > 0)
        {
            Directory.CreateDirectory(ctx.ProfileDir);
            psi.ArgumentList.Add("--user-data-dir=" + ctx.ProfileDir);
        }
        psi.ArgumentList.Add(url);
        if (ctx.WorkDir.Length > 0) { Directory.CreateDirectory(ctx.WorkDir); psi.WorkingDirectory = ctx.WorkDir; }
        // Claude Desktop transmet son environnement a Claude Code, et aux liens qu'il ouvre.
        if (ctx.ClaudeConfigDir.Length > 0)
        {
            Directory.CreateDirectory(ctx.ClaudeConfigDir);
            psi.Environment["CLAUDE_CONFIG_DIR"] = ctx.ClaudeConfigDir;
        }
        else psi.Environment.Remove("CLAUDE_CONFIG_DIR");
        Process.Start(psi);
        return 0;
    }

    // Une boite TaskDialog : un bouton par contexte, le premier contexte isole par defaut
    // (le profil par defaut recoit deja le lien tout seul).
    static Ctx? ChooseContext(List<Ctx> contexts)
    {
        if (contexts.Count == 0) return null;
        var strings = new List<nint>();
        nint Str(string s) { nint p = System.Runtime.InteropServices.Marshal.StringToHGlobalUni(s); strings.Add(p); return p; }
        try
        {
            var buttons = new Native.TASKDIALOG_BUTTON[contexts.Count];
            for (int i = 0; i < contexts.Count; i++)
                buttons[i] = new Native.TASKDIALOG_BUTTON { nButtonID = 100 + i, pszButtonText = (char*)Str(contexts[i].Alias) };
            int isolated = contexts.FindIndex(c => c.ProfileDir.Length > 0);

            fixed (Native.TASKDIALOG_BUTTON* pButtons = buttons)
            {
                var config = new Native.TASKDIALOGCONFIG
                {
                    cbSize = (uint)sizeof(Native.TASKDIALOGCONFIG),
                    dwFlags = Native.TDF_USE_COMMAND_LINKS | Native.TDF_ALLOW_DIALOG_CANCELLATION,
                    dwCommonButtons = Native.TDCBF_CANCEL_BUTTON,
                    pszWindowTitle = (char*)Str("No Mix-up Router"),
                    pszMainInstruction = (char*)Str("Terminer la connexion Claude dans quel contexte ?"),
                    pszContent = (char*)Str("Le lien de connexion sera confie a la fenetre Claude Desktop de ce contexte."),
                    cButtons = (uint)buttons.Length,
                    pButtons = pButtons,
                    nDefaultButton = 100 + Math.Max(0, isolated),
                };
                int pressed = 0;
                if (Native.TaskDialogIndirect(&config, &pressed, null, null) != 0) return null;
                int index = pressed - 100;
                return index >= 0 && index < contexts.Count ? contexts[index] : null;
            }
        }
        finally
        {
            foreach (nint p in strings) System.Runtime.InteropServices.Marshal.FreeHGlobal(p);
        }
    }
}
