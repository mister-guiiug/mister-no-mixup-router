using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace NoMixup.Router;

// Signature des liens : HMAC-SHA256(cle, conteneur \n url \n ts), en hexadecimal minuscule,
// valable 2 minutes. La cle (32 octets aleatoires) est rangee dans state\router.key :
//  - chiffree par DPAPI pour l'utilisateur Windows courant (une copie du fichier ne sert
//    a rien sous un autre compte ou sur un autre poste) ;
//  - lisible par ce seul utilisateur (ACL sans heritage).
// Une ancienne cle en clair (32 octets) est reprise telle quelle et chiffree au passage.
static unsafe partial class Router
{
    const int SignatureValiditySeconds = 120;
    static readonly byte[] KeyEntropy = Encoding.UTF8.GetBytes("mister-no-mixup-router");

    internal static string Sign(string container, string url, string ts)
    {
        byte[] mac = HMACSHA256.HashData(GetOrCreateKey(), Encoding.UTF8.GetBytes(container + "\n" + url + "\n" + ts));
        return Convert.ToHexStringLower(mac);
    }

    internal static bool Verify(string container, string url, string ts, string sig)
    {
        if (sig.Length != 64 || !long.TryParse(ts, out long t)) return false;
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - t) > SignatureValiditySeconds) return false;
        byte[] expected = Encoding.ASCII.GetBytes(Sign(container, url, ts));
        byte[] given = Encoding.ASCII.GetBytes(sig.ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    static byte[] GetOrCreateKey()
    {
        if (File.Exists(KeyPath))
        {
            byte[] stored = File.ReadAllBytes(KeyPath);
            if (stored.Length != 32) return Unprotect(stored);
            try { WriteKey(Protect(stored)); Log("cle de signature chiffree par DPAPI"); }
            catch (Exception e) { Log("cle non chiffree : " + e.GetType().Name); }
            return stored;
        }
        byte[] key = RandomNumberGenerator.GetBytes(32);
        WriteKey(Protect(key));
        return key;
    }

    static void WriteKey(byte[] data)
    {
        Directory.CreateDirectory(StateDir);
        var security = new FileSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
        string temp = KeyPath + ".tmp";
        File.Delete(temp);
        using (FileStream f = new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, security))
            f.Write(data);
        File.Move(temp, KeyPath, overwrite: true);   // le fichier deplace garde son ACL
    }

    /// <summary>Etat de la cle pour --status : absente, en clair (ancienne) ou chiffree.</summary>
    internal static string KeyState()
    {
        if (!File.Exists(KeyPath)) return "absente";
        byte[] stored = File.ReadAllBytes(KeyPath);
        if (stored.Length == 32) return "en clair";
        try { return Unprotect(stored).Length == 32 ? "chiffree" : "illisible"; }
        catch { return "illisible"; }
    }

    static byte[] Protect(byte[] plain) => Dpapi(plain, protect: true);
    static byte[] Unprotect(byte[] cipher) => Dpapi(cipher, protect: false);

    static byte[] Dpapi(byte[] input, bool protect)
    {
        fixed (byte* pIn = input)
        fixed (byte* pEntropy = KeyEntropy)
        {
            var inBlob = new Native.DATA_BLOB { cbData = input.Length, pbData = pIn };
            var entropy = new Native.DATA_BLOB { cbData = KeyEntropy.Length, pbData = pEntropy };
            Native.DATA_BLOB outBlob = default;
            int ok = protect
                ? Native.CryptProtectData(&inBlob, null, &entropy, 0, 0, Native.CRYPTPROTECT_UI_FORBIDDEN, &outBlob)
                : Native.CryptUnprotectData(&inBlob, null, &entropy, 0, 0, Native.CRYPTPROTECT_UI_FORBIDDEN, &outBlob);
            if (ok == 0) throw new CryptographicException("DPAPI : echec (" + System.Runtime.InteropServices.Marshal.GetLastPInvokeError() + ")");
            try { return new ReadOnlySpan<byte>(outBlob.pbData, outBlob.cbData).ToArray(); }
            finally { Native.LocalFree((nint)outBlob.pbData); }
        }
    }
}
