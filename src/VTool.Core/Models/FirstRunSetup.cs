namespace VTool.Core.Models;

public sealed record FirstRunDraft
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public required ProfileId ProfileId { get; init; }

    public SetupStep LastStep { get; init; } = SetupStep.Image;

    public ManagedAsset? NormalImage { get; init; }

    public bool ImportedLegacyProfile { get; init; }

    public AudioInputDevice? Microphone { get; init; }

    public bool BrightnessEnabled { get; init; } = true;

    public bool JumpEnabled { get; init; } = true;

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    public static FirstRunDraft CreateDefault(DateTimeOffset now) => new()
    {
        ProfileId = ProfileId.New(),
        UpdatedAtUtc = now.ToUniversalTime(),
    };
}

public sealed record AudioInputDevice(
    string EndpointId,
    string DisplayName,
    bool IsSystemDefault);

public sealed record ApplicationAudioSource(
    string Identity,
    string DisplayName);

public sealed record AvatarReactionSnapshot(
    double Brightness,
    double OffsetY,
    bool VoiceDetected);

public static class AvatarReactionCalculator
{
    private const double VoiceThreshold = 0.03;

    public static double SmoothLevel(double previous, double input)
    {
        var next = Math.Max(input, previous * 0.72);
        // End the decay only on silence. At this level the remaining jump
        // is under 0.0001 DIP, but the changing double still wakes bindings.
        return input == 0 && next < 0.000001 ? 0 : next;
    }

    public static AvatarReactionSnapshot Calculate(double normalizedLevel, bool reducedMotion)
    {
        var level = double.IsFinite(normalizedLevel)
            ? Math.Clamp(normalizedLevel, 0, 1)
            : 0;
        var reaction = Math.Clamp(level / 0.20, 0, 1);
        return new AvatarReactionSnapshot(
            Brightness: 0.72 + (0.28 * reaction),
            OffsetY: reducedMotion ? 0 : -14 * reaction,
            VoiceDetected: level >= VoiceThreshold);
    }
}
