global using static FireURQ.Runtime.DelphiWindows;
global using TKeyboardState = System.Byte[];
global using HICON = System.IntPtr;
global using HRSRC = System.IntPtr;
global using HGLOBAL = System.IntPtr;
global using Windows = FireURQ.Runtime.DelphiWindows;
global using SysInit = FireURQ.Runtime.DelphiWindows;

using System.Runtime.InteropServices;

namespace FireURQ.Runtime;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct TLogFont
{
    public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
    public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet;
    public byte lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
    public string lfFaceName;
}

[UnmanagedFunctionPointer(CallingConvention.Winapi)]
internal delegate IntPtr WindowProcedure(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct TWndClass
{
    public uint style;
    public WindowProcedure lpfnWndProc;
    public int cbClsExtra, cbWndExtra;
    public IntPtr hInstance, hIcon, hCursor, hbrBackground;
    public string? lpszMenuName, lpszClassName;
}

[StructLayout(LayoutKind.Sequential)]
internal struct TMsg
{
    public IntPtr hwnd;
    public uint message;
    public UIntPtr wParam;
    public IntPtr lParam;
    public uint time;
    public TPoint pt;
    public uint lPrivate;
}

internal static class DelphiWindows
{
    public const uint CS_VREDRAW = 1, CS_HREDRAW = 2, CS_DBLCLKS = 8, CS_OWNDC = 0x20;
    public const int SND_SYNC = 0, SND_NODEFAULT = 2, SND_MEMORY = 4;
    public const int MB_OK = 0, MB_ICONERROR = 0x10;
    public const int CSIDL_APPDATA = 0x1a, CSIDL_FONTS = 0x14, SHGFP_TYPE_CURRENT = 0;
    public const uint OFN_OVERWRITEPROMPT = 2, OFN_FILEMUSTEXIST = 0x1000,
        OFN_LONGNAMES = 0x200000, OFN_ENABLESIZING = 0x800000;
    public const uint PM_REMOVE = 1;

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr LoadLibrary(IntPtr fileName);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FreeLibrary(IntPtr module);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW", ExactSpelling = true)]
    public static extern bool PeekMessage(out TMsg message, IntPtr window, uint first, uint last, uint flags);

    [DllImport("user32.dll", EntryPoint = "DispatchMessageW", ExactSpelling = true)]
    public static extern IntPtr DispatchMessage(in TMsg message);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
    public static extern bool PostMessage(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern bool GetCursorPos(out TPoint point);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern bool GetClientRect(IntPtr window, out TRect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern IntPtr WindowFromPoint(TPoint point);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", EntryPoint = "MapWindowPoints", ExactSpelling = true)]
    private static extern int MapRectNative(IntPtr from, IntPtr to, ref TRect rect, uint count);

    public static int MapWindowPoints(IntPtr from, IntPtr to, ref TRect rect, uint count)
    {
        if (count > 2)
            throw new ArgumentOutOfRangeException(nameof(count));
        return MapRectNative(from, to, ref rect, count);
    }

    public static bool SUCCEEDED(int result) => result >= 0;
    public static uint GetTickCount => unchecked((uint)Environment.TickCount);

    [DllImport("winmm.dll", ExactSpelling = true)]
    public static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll", ExactSpelling = true)]
    public static extern uint timeEndPeriod(uint period);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern int SetErrorMode(int mode);

    [DllImport("user32.dll", EntryPoint = "IsCharAlphaW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsCharAlpha(ushort character);

    [DllImport("user32.dll", EntryPoint = "IsCharAlphaNumericW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsCharAlphaNumeric(ushort character);

    public const int BLACK_BRUSH = 4;

    // Windows retains the callback after RegisterClassW returns.
    private static readonly Dictionary<(IntPtr, string), WindowProcedure> windowProcedures = new();

    [DllImport("user32.dll", EntryPoint = "RegisterClassW", ExactSpelling = true, SetLastError = true)]
    private static extern ushort RegisterClassNative(in TWndClass windowClass);

    [DllImport("user32.dll", EntryPoint = "UnregisterClassW", ExactSpelling = true,
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterClassNative(string className, IntPtr instance);

    public static ushort RegisterClass(TWndClass windowClass)
    {
        ArgumentNullException.ThrowIfNull(windowClass.lpszClassName);
        lock (windowProcedures)
        {
            ushort atom = RegisterClassNative(in windowClass);
            if (atom != 0)
                windowProcedures[(windowClass.hInstance, windowClass.lpszClassName.ToUpperInvariant())] = windowClass.lpfnWndProc;
            return atom;
        }
    }

    public static bool UnregisterClass(string className, IntPtr instance)
    {
        lock (windowProcedures)
        {
            if (!UnregisterClassNative(className, instance)) return false;
            windowProcedures.Remove((instance, className.ToUpperInvariant()));
            return true;
        }
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", ExactSpelling = true,
        CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyWindow(IntPtr window);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    public static extern IntPtr GetStockObject(int objectIndex);

    public const uint WM_CREATE = 0x0001;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_PAINT = 0x000F;
    public const uint WM_ACTIVATEAPP = 0x001C;
    public const uint WM_SETCURSOR = 0x0020;
    public const uint WM_SETICON = 0x0080;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSKEYUP = 0x0105;
    public const uint WM_SYSCOMMAND = 0x0112;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_LBUTTONDBLCLK = 0x0203;
    public const uint WM_RBUTTONDOWN = 0x0204;
    public const uint WM_RBUTTONUP = 0x0205;
    public const uint WM_RBUTTONDBLCLK = 0x0206;
    public const uint WM_MBUTTONDOWN = 0x0207;
    public const uint WM_MBUTTONUP = 0x0208;
    public const uint WM_MBUTTONDBLCLK = 0x0209;
    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_MOUSEWHEEL = 0x020A;
    public const uint WM_QUIT = 0x0012;

    public const uint MM_MCINOTIFY = 0x03B9;
    public const nuint MCI_NOTIFY_SUCCESSFUL = 0x0001;
    public const nuint SC_CLOSE = 0xF060;

    public const nuint VK_F4 = 0x73;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_CAPITAL = 0x14;
    public const int VK_NUMLOCK = 0x90;
    public const int VK_SCROLL = 0x91;

    public const int FW_BOLD = 700;
    public const byte DEFAULT_CHARSET = 1;
    public const byte OUT_DEFAULT_PRECIS = 0;
    public const byte CLIP_DEFAULT_PRECIS = 0;
    public const byte PROOF_QUALITY = 2;
    public const byte DEFAULT_PITCH = 0;
    public const byte FF_DONTCARE = 0;

    public const int SM_CXSCREEN = 0, SM_CYSCREEN = 1, SM_CYCAPTION = 4;
    [DllImport("user32.dll", EntryPoint = "MessageBoxW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    public static extern int MessageBox(IntPtr owner, string text, string caption, int flags);

    [DllImport("user32.dll", EntryPoint = "SetWindowTextW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    public static extern bool SetWindowText(IntPtr window, string title);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int ToAscii(uint key, uint scan, byte[] state, out ushort characters, uint flags);

    public static int TranslateKey(int key, int scan, byte[] state) =>
        ToAscii((uint)key, (uint)scan, state, out ushort characters, 0) > 0 ? characters : 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct MidiOutCaps
    {
        public ushort Manufacturer, Product;
        public uint DriverVersion;
        public fixed char Name[32];
        public ushort Technology, Voices, Notes, ChannelMask;
        public uint Support;
    }

    [DllImport("winmm.dll", EntryPoint = "midiOutGetNumDevs", ExactSpelling = true)]
    public static extern uint MidiDeviceCount();

    [DllImport("winmm.dll", EntryPoint = "midiOutGetDevCapsW", ExactSpelling = true)]
    private static extern uint GetMidiCaps(UIntPtr index, out MidiOutCaps caps, uint size);

    public static unsafe bool IsSoftwareSynth(int index) =>
        GetMidiCaps((UIntPtr)(uint)index, out var caps, (uint)sizeof(MidiOutCaps)) == 0 && caps.Technology == 7;

    public const int SM_CXFIXEDFRAME = 7, SM_CYFIXEDFRAME = 8;
    public const int WS_POPUP = unchecked((int)0x80000000), WS_VISIBLE = 0x10000000;
    public const int WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000;
    public const int SW_SHOW = 5, GCL_HICON = -14;
    public static readonly IntPtr IDI_APPLICATION = new(32512);

    public const int HTCLIENT = 1;
    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public static readonly IntPtr IDC_ARROW = new(32512);

    public static TRect Rect(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = right, Bottom = bottom };

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    public static IntPtr MainInstance => GetModuleHandle(null);
    public static IntPtr HInstance => MainInstance;

    // Delphi 7 PChar arguments may be ANSI names or MAKEINTRESOURCE identifiers.
    [DllImport("kernel32.dll", EntryPoint = "FindResourceA", ExactSpelling = true)]
    public static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern uint SizeofResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern IntPtr LockResource(IntPtr resource);

    [DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true)]
    public static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

    [DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr LoadIcon(IntPtr instance, string name);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    public static extern IntPtr SendMessage(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", ExactSpelling = true)]
    private static extern UIntPtr SetClassLongPtr64(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetClassLongW", ExactSpelling = true)]
    private static extern uint SetClassLong32(IntPtr window, int index, int value);

    public static UIntPtr SetClassLong(IntPtr window, int index, IntPtr value) =>
        IntPtr.Size == 8 ? SetClassLongPtr64(window, index, value) : SetClassLong32(window, index, value.ToInt32());

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    public static extern IntPtr DefWindowProc(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll", EntryPoint = "SetFocus")]
    public static extern IntPtr SetFocus(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "SetCursor")]
    public static extern IntPtr SetCursor(IntPtr cursor);

    [DllImport("user32.dll", EntryPoint = "LoadCursorW")]
    public static extern IntPtr LoadCursor(IntPtr instance, IntPtr cursorName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr window, out TRect rectangle);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLongNative(IntPtr window, int index);

    public static int GetWindowLong(IntPtr window, int index) =>
        GetWindowLongNative(window, index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLongNative(IntPtr window, int index, int value);

    public static int SetWindowLong(IntPtr window, int index, int value) =>
        SetWindowLongNative(window, index, value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetKeyboardState([Out] byte[] state);

    [DllImport("user32.dll")]
    public static extern IntPtr SetCapture(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ReleaseCapture();

    [DllImport("winmm.dll", EntryPoint = "timeGetTime")]
    public static extern uint timeGetTime();

    [DllImport("winmm.dll", EntryPoint = "mciSendStringA", ExactSpelling = true,
        CharSet = CharSet.Ansi)]
    private static extern int SendMciCommand(string command, [Out] byte[]? reply,
        uint capacity, IntPtr callback);

    public static int mciSendString(string command, byte[]? reply, int capacity, IntPtr callback)
    {
        if ((uint)capacity > (uint)(reply?.Length ?? 0))
            throw new ArgumentOutOfRangeException(nameof(capacity));
        return SendMciCommand(command, reply, (uint)capacity, callback);
    }

    [DllImport("winmm.dll", EntryPoint = "midiOutSetVolume")]
    public static extern int midiOutSetVolume(IntPtr device, uint volume);

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")]
    private static extern bool PlaySoundNative(IntPtr sound, IntPtr module, uint flags);

    public static bool PlaySound(IntPtr sound, object? module, int flags) =>
        PlaySoundNative(sound, IntPtr.Zero, unchecked((uint)flags));
}
