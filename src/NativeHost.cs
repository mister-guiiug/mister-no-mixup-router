using System.Text;
using System.Text.Json;

namespace NoMixup.Router;

// Hote native messaging "claude_contexts", lance par Firefox pour l'extension No Mix-up.
// Un message par lancement : longueur sur 4 octets (petit-boutiste) puis JSON UTF-8, 1 Mo au plus.
//   {cmd:"contexts"}                    -> {ok:true, contexts:[{alias, container, color, icon}]}
//   {cmd:"verify", name, url, ts, sig}  -> {ok:true|false}
//   autre                               -> {ok:false, error}
static class NativeHost
{
    public static int Run()
    {
        Stream stdout = Console.OpenStandardOutput();
        try
        {
            Stream stdin = Console.OpenStandardInput();
            byte[]? lengthBytes = ReadExact(stdin, 4);
            if (lengthBytes == null) return 0;
            int length = BitConverter.ToInt32(lengthBytes, 0);
            if (length <= 0 || length > 1024 * 1024) throw new InvalidDataException("taille de message invalide");
            byte[] body = ReadExact(stdin, length) ?? throw new InvalidDataException("message tronque");
            using JsonDocument request = JsonDocument.Parse(body);
            if (request.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("message JSON invalide");
            Handle(request.RootElement, stdout);
            return 0;
        }
        catch (Exception e)
        {
            Router.Log("native ERREUR " + e.GetType().Name + ": " + e.Message);
            try { Reply(stdout, w => { w.WriteBoolean("ok", false); w.WriteString("error", e.Message); }); } catch { }
            return 1;
        }
    }

    static void Handle(JsonElement request, Stream stdout)
    {
        Config cfg = Config.Load();
        string cmd = Config.Str(request, "cmd");
        if (cmd == "contexts")
        {
            List<Ctx> withContainer = cfg.Contexts.FindAll(c => c.Container.Length > 0);
            Router.Log("native contexts (" + withContainer.Count + ")");
            Reply(stdout, w =>
            {
                w.WriteBoolean("ok", true);
                w.WriteStartArray("contexts");
                foreach (Ctx c in withContainer)
                {
                    w.WriteStartObject();
                    w.WriteString("alias", c.Alias);
                    w.WriteString("container", c.Container);
                    w.WriteString("color", c.Color);
                    w.WriteString("icon", c.Icon);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
            return;
        }
        if (cmd == "verify")
        {
            string name = Config.Str(request, "name");
            bool known = cfg.Contexts.Exists(c => c.Container.Length > 0 && c.Container == name);
            bool ok = known && Router.Verify(name, Config.Str(request, "url"), Config.Str(request, "ts"), Config.Str(request, "sig"));
            Router.Log("native verify " + name + " -> " + (ok ? "ok" : known ? "signature refusee" : "conteneur inconnu"));
            Reply(stdout, w => w.WriteBoolean("ok", ok));
            return;
        }
        Reply(stdout, w => { w.WriteBoolean("ok", false); w.WriteString("error", "commande inconnue"); });
    }

    static byte[]? ReadExact(Stream s, int n)
    {
        var buffer = new byte[n];
        int read = 0;
        while (read < n)
        {
            int r = s.Read(buffer, read, n - read);
            if (r <= 0) return null;
            read += r;
        }
        return buffer;
    }

    static void Reply(Stream s, Action<Utf8JsonWriter> body)
    {
        var json = new MemoryStream();
        using (var w = new Utf8JsonWriter(json))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }
        byte[] bytes = json.ToArray();
        s.Write(BitConverter.GetBytes(bytes.Length));
        s.Write(bytes);
        s.Flush();
    }
}
