using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Les appels Windows passent par LibraryImport (code genere a la compilation,
// compatible NativeAOT) et des structures sans marshalling.
[assembly: DisableRuntimeMarshalling]

namespace NoMixup.Router;

static unsafe partial class Native
{
    // ---------- processus ----------
    public const uint TH32CS_SNAPPROCESS = 0x2;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const int ProcessCommandLineInformation = 60;

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public nint th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        public fixed char szExeFile[260];
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint CreateToolhelp32Snapshot(uint flags, uint pid);

    [LibraryImport("kernel32.dll")]
    public static partial int Process32FirstW(nint snapshot, PROCESSENTRY32W* entry);

    [LibraryImport("kernel32.dll")]
    public static partial int Process32NextW(nint snapshot, PROCESSENTRY32W* entry);

    [LibraryImport("kernel32.dll")]
    public static partial int CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    public static partial nint OpenProcess(uint access, int inherit, int pid);

    [LibraryImport("kernel32.dll")]
    public static partial int QueryFullProcessImageNameW(nint process, int flags, char* name, int* size);

    // Ligne de commande d'un autre processus (Windows 8.1+), sans WMI ni lecture de sa memoire.
    [LibraryImport("ntdll.dll")]
    public static partial int NtQueryInformationProcess(nint process, int infoClass, void* info, int length, int* returnLength);

    // ---------- console (exe fenetre : se rattacher a la console qui l'a lance) ----------
    [LibraryImport("kernel32.dll")]
    public static partial int AttachConsole(int processId);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetStdHandle(int handle);

    // ---------- shell ----------
    [LibraryImport("shell32.dll")]
    public static partial void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);
    public const int SHCNE_ASSOCCHANGED = 0x08000000;

    // ---------- DPAPI ----------
    [StructLayout(LayoutKind.Sequential)]
    public struct DATA_BLOB
    {
        public int cbData;
        public byte* pbData;
    }

    public const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    [LibraryImport("crypt32.dll", SetLastError = true)]
    public static partial int CryptProtectData(DATA_BLOB* dataIn, char* description, DATA_BLOB* entropy,
                                               nint reserved, nint prompt, int flags, DATA_BLOB* dataOut);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    public static partial int CryptUnprotectData(DATA_BLOB* dataIn, char** description, DATA_BLOB* entropy,
                                                 nint reserved, nint prompt, int flags, DATA_BLOB* dataOut);

    [LibraryImport("kernel32.dll")]
    public static partial nint LocalFree(nint memory);

    // ---------- TaskDialog (comctl32 v6, voir app.manifest) ----------
    // commctrl.h declare ces structures avec pshpack1 : Pack = 1.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOG_BUTTON
    {
        public int nButtonID;
        public char* pszButtonText;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public nint hwndParent;
        public nint hInstance;
        public int dwFlags;
        public int dwCommonButtons;
        public char* pszWindowTitle;
        public nint hMainIcon;
        public char* pszMainInstruction;
        public char* pszContent;
        public uint cButtons;
        public TASKDIALOG_BUTTON* pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public TASKDIALOG_BUTTON* pRadioButtons;
        public int nDefaultRadioButton;
        public char* pszVerificationText;
        public char* pszExpandedInformation;
        public char* pszExpandedControlText;
        public char* pszCollapsedControlText;
        public nint hFooterIcon;
        public char* pszFooter;
        public nint pfCallback;
        public nint lpCallbackData;
        public uint cxWidth;
    }

    public const int TDF_ALLOW_DIALOG_CANCELLATION = 0x0008;
    public const int TDF_USE_COMMAND_LINKS = 0x0010;
    public const int TDCBF_CANCEL_BUTTON = 0x0008;
    public const int IDCANCEL = 2;

    [LibraryImport("comctl32.dll")]
    public static partial int TaskDialogIndirect(TASKDIALOGCONFIG* config, int* button, int* radioButton, int* verificationChecked);
}
