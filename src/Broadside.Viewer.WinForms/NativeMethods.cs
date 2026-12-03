using System.Runtime.InteropServices;

namespace Broadside.Viewer.WinForms;

/// <summary>The Win32 pointer input the view reads for touch and pen (<c>WM_POINTER*</c>, Windows 8 and later).</summary>
internal static partial class NativeMethods
{
    public const int WM_POINTERUPDATE = 0x0245;
    public const int WM_POINTERDOWN = 0x0246;
    public const int WM_POINTERUP = 0x0247;
    public const int WM_POINTERCAPTURECHANGED = 0x024C;
    public const int WM_MOUSEHWHEEL = 0x020E;

    public const int PT_TOUCH = 2;
    public const int PT_PEN = 3;

    /// <summary>The <c>POINTER_MESSAGE_FLAG_INCONTACT</c> bit of a pointer message's high word of <c>wParam</c>.</summary>
    public const int PointerMessageFlagInContact = 0x4;

    public const uint PEN_FLAG_INVERTED = 0x2;
    public const uint PEN_FLAG_ERASER = 0x4;

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetPointerType(uint pointerId, out int pointerType);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetPointerPenInfo(uint pointerId, out POINTER_PEN_INFO penInfo);

    /// <summary>The pointer's id: the low word of a pointer message's <c>wParam</c>.</summary>
    public static uint PointerId(nint wParam) => (uint)(wParam & 0xFFFF);

    /// <summary>The pointer message's flags: the high word of its <c>wParam</c>.</summary>
    public static int PointerFlags(nint wParam) => (int)((wParam >> 16) & 0xFFFF);

    /// <summary>The screen point of a pointer or wheel message's <c>lParam</c> (signed: monitors left of or above the primary are negative).</summary>
    public static System.Drawing.Point ScreenPoint(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

    /// <summary>The wheel distance of a wheel message's <c>wParam</c>: 120 per notch.</summary>
    public static int WheelDelta(nint wParam) => (short)((wParam >> 16) & 0xFFFF);

#pragma warning disable CA1815, CA1051, SA1307 // interop layout: public fields, the Win32 names
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_INFO
    {
        public int pointerType;
        public uint pointerId;
        public uint frameId;
        public uint pointerFlags;
        public nint sourceDevice;
        public nint hwndTarget;
        public POINT ptPixelLocation;
        public POINT ptHimetricLocation;
        public POINT ptPixelLocationRaw;
        public POINT ptHimetricLocationRaw;
        public uint dwTime;
        public uint historyCount;
        public int InputData;
        public uint dwKeyStates;
        public ulong PerformanceCount;
        public int ButtonChangeType;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_PEN_INFO
    {
        public POINTER_INFO pointerInfo;
        public uint penFlags;
        public uint penMask;
        public uint pressure;
        public uint rotation;
        public int tiltX;
        public int tiltY;
    }
#pragma warning restore CA1815, CA1051, SA1307
}
