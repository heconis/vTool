using System.IO;

namespace VTool.TechnicalSpike;

internal static class CommandLineOptions
{
    public static string? GetDiagnosticsPath(IReadOnlyList<string> args)
    {
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (string.Equals(args[index], "--diagnostics", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(args[index + 1]);
            }
        }

        return null;
    }
}
