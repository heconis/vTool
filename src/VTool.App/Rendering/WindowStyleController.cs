using System.Runtime.InteropServices;

namespace VTool.App.Rendering;

internal static partial class WindowStyleController
{
    private const int GwlStyle = -16;
    private const long WsMinimizeBox = 0x00020000L;
    private const int WmSysCommand = 0x0112;
    private const int ScMinimize = 0xF020;
    private const int SmCxDoubleClick = 36;
    private const int SmCyDoubleClick = 37;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;

    public static void DisableMinimize(IntPtr window)
    {
        var style = GetWindowLongPtr(window, GwlStyle).ToInt64();
        SetWindowLongPtr(window, GwlStyle, new IntPtr(style & ~WsMinimizeBox));
        SetWindowPos(
            window,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoSize | SwpNoMove | SwpNoZOrder | SwpFrameChanged);
    }

    public static bool IsMinimizeRequest(int message, IntPtr wParam) =>
        message == WmSysCommand && (wParam.ToInt64() & 0xFFF0) == ScMinimize;

    public static uint DoubleClickTime => GetDoubleClickTime();

    public static int DoubleClickWidth => GetSystemMetrics(SmCxDoubleClick);

    public static int DoubleClickHeight => GetSystemMetrics(SmCyDoubleClick);

    public static bool TryGetClientSize(IntPtr window, out int width, out int height)
    {
        if (GetClientRect(window, out var rectangle))
        {
            width = Math.Max(rectangle.Right - rectangle.Left, 1);
            height = Math.Max(rectangle.Bottom - rectangle.Top, 1);
            return true;
        }

        width = 1;
        height = 1;
        return false;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial IntPtr GetWindowLongPtr(IntPtr window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(IntPtr window, out NativeRectangle rectangle);

    [LibraryImport("user32.dll")]
    private static partial uint GetDoubleClickTime();

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
