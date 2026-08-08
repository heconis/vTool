using System.Runtime.InteropServices;
using VTool.Core.Models;

namespace VTool.App.Rendering;

internal sealed class GlobalHotkeyController : IDisposable
{
    public const int HotkeyMessage = 0x0312;
    private const uint AltModifier = 0x0001;
    private const uint ControlModifier = 0x0002;
    private const uint ShiftModifier = 0x0004;
    private const uint WindowsModifier = 0x0008;
    private const uint NoRepeatModifier = 0x4000;
    private const int FirstIdentifier = 0x5100;
    private readonly IntPtr _windowHandle;
    private readonly Dictionary<int, HotkeyTarget> _targets = [];

    public GlobalHotkeyController(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
    }

    public IReadOnlyList<HotkeyRegistrationFailure> Rebuild(IEnumerable<HotkeyRegistration> hotkeys)
    {
        UnregisterAll();
        var failures = new List<HotkeyRegistrationFailure>();
        var identifier = FirstIdentifier;
        foreach (var registration in hotkeys)
        {
            if (!HotkeyKey.TryGetVirtualKey(registration.Hotkey.Key, out var virtualKey))
            {
                failures.Add(new HotkeyRegistrationFailure(registration.Target, registration.Hotkey));
                continue;
            }

            var modifiers = NoRepeatModifier | GetModifiers(registration.Hotkey.Modifiers);
            if (RegisterHotKey(_windowHandle, identifier, modifiers, virtualKey))
            {
                _targets.Add(identifier, registration.Target);
            }
            else
            {
                failures.Add(new HotkeyRegistrationFailure(registration.Target, registration.Hotkey));
            }

            identifier++;
        }

        return failures;
    }

    public bool TryResolve(IntPtr wParam, out HotkeyTarget target) =>
        _targets.TryGetValue(wParam.ToInt32(), out target);

    public void Dispose() => UnregisterAll();

    private void UnregisterAll()
    {
        foreach (var identifier in _targets.Keys)
        {
            UnregisterHotKey(_windowHandle, identifier);
        }

        _targets.Clear();
    }

    private static uint GetModifiers(IEnumerable<HotkeyModifier> modifiers) => modifiers.Aggregate(
        0u,
        static (result, modifier) => result | (modifier switch
        {
            HotkeyModifier.Alt => AltModifier,
            HotkeyModifier.Control => ControlModifier,
            HotkeyModifier.Shift => ShiftModifier,
            HotkeyModifier.Windows => WindowsModifier,
            _ => 0,
        }));

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr windowHandle, int identifier, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int identifier);
}

internal readonly record struct HotkeyTarget(ExpressionId? ExpressionId, bool OpensSettings)
{
    public static HotkeyTarget ForExpression(ExpressionId expressionId) => new(expressionId, false);

    public static HotkeyTarget ForSettings() => new(null, true);
}

internal sealed record HotkeyRegistration(HotkeyTarget Target, Hotkey Hotkey);

internal sealed record HotkeyRegistrationFailure(HotkeyTarget Target, Hotkey Hotkey);
