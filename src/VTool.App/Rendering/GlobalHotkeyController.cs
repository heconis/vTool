using System.Runtime.InteropServices;
using VTool.Core.Models;

namespace VTool.App.Rendering;

internal sealed class GlobalHotkeyController : IDisposable
{
    public const int HotkeyMessage = 0x0312;
    private const uint AltModifier = 0x0001;
    private const int FirstIdentifier = 0x5100;
    private readonly IntPtr _windowHandle;
    private readonly Dictionary<int, ExpressionId> _expressions = [];

    public GlobalHotkeyController(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
    }

    public IReadOnlyList<string> Rebuild(IEnumerable<(ExpressionId ExpressionId, string Key)> hotkeys)
    {
        UnregisterAll();
        var failures = new List<string>();
        var identifier = FirstIdentifier;
        foreach (var (expressionId, key) in hotkeys)
        {
            if (!TryGetVirtualKey(key, out var virtualKey))
            {
                continue;
            }

            if (RegisterHotKey(_windowHandle, identifier, AltModifier, virtualKey))
            {
                _expressions.Add(identifier, expressionId);
            }
            else
            {
                failures.Add(key);
            }

            identifier++;
        }

        return failures;
    }

    public bool TryResolve(IntPtr wParam, out ExpressionId expressionId) =>
        _expressions.TryGetValue(wParam.ToInt32(), out expressionId);

    public void Dispose() => UnregisterAll();

    private void UnregisterAll()
    {
        foreach (var identifier in _expressions.Keys)
        {
            UnregisterHotKey(_windowHandle, identifier);
        }

        _expressions.Clear();
    }

    private static bool TryGetVirtualKey(string key, out uint virtualKey)
    {
        virtualKey = 0;
        if (key.Length != 2 || char.ToLowerInvariant(key[0]) != 'd' || !char.IsDigit(key[1]))
        {
            return false;
        }

        virtualKey = key[1];
        return true;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr windowHandle, int identifier, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int identifier);
}
