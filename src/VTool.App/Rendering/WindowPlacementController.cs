using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using VTool.Core.Models;

namespace VTool.App.Rendering;

internal static class WindowPlacementController
{
    private const double MinimumVisibleWidth = 160;
    private const double MinimumVisibleHeight = 80;

    public static void Restore(Window window, WindowPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(placement);

        var monitorExists = placement.MonitorDeviceName is null
            || GetMonitorDeviceNames().Contains(placement.MonitorDeviceName, StringComparer.Ordinal);
        var workArea = monitorExists
            ? new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight)
            : SystemParameters.WorkArea;
        var width = Math.Clamp(placement.Width, window.MinWidth, Math.Max(workArea.Width, window.MinWidth));
        var height = Math.Clamp(placement.Height, window.MinHeight, Math.Max(workArea.Height, window.MinHeight));
        var left = Math.Clamp(
            placement.Left,
            workArea.Left - width + MinimumVisibleWidth,
            workArea.Right - MinimumVisibleWidth);
        var top = Math.Clamp(
            placement.Top,
            workArea.Top,
            workArea.Bottom - MinimumVisibleHeight);

        window.Left = left;
        window.Top = top;
        window.Width = width;
        window.Height = height;
        if (monitorExists && placement.Maximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    public static WindowPlacement Capture(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.Width, window.Height)
            : window.RestoreBounds;
        var handle = new WindowInteropHelper(window).Handle;
        var deviceName = handle == IntPtr.Zero ? null : GetMonitorDeviceName(handle);
        return new WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = window.WindowState == WindowState.Maximized,
            MonitorDeviceName = deviceName,
        };
    }

    private static IReadOnlyList<string> GetMonitorDeviceNames()
    {
        var names = new List<string>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = MonitorInfo.Create();
            if (GetMonitorInfo(monitor, ref info))
            {
                names.Add(info.DeviceName);
            }

            return true;
        }, IntPtr.Zero);
        return names;
    }

    private static string? GetMonitorDeviceName(IntPtr window)
    {
        var monitor = MonitorFromWindow(window, 2);
        if (monitor == IntPtr.Zero)
        {
            return null;
        }

        var info = MonitorInfo.Create();
        return GetMonitorInfo(monitor, ref info) ? info.DeviceName : null;
    }

    private delegate bool MonitorEnumProcedure(
        IntPtr monitor,
        IntPtr deviceContext,
        IntPtr monitorRectangle,
        IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(
        IntPtr deviceContext,
        IntPtr clipRectangle,
        MonitorEnumProcedure callback,
        IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRectangle Monitor;
        public NativeRectangle WorkArea;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;

        public static MonitorInfo Create() => new()
        {
            Size = Marshal.SizeOf<MonitorInfo>(),
            DeviceName = string.Empty,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
