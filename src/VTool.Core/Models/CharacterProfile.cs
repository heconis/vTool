namespace VTool.Core.Models;

public sealed record CharacterProfile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public required ProfileId ProfileId { get; init; }

    public required string Name { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    public required ExpressionId BaseExpressionId { get; init; }

    public required ExpressionId ActiveExpressionId { get; init; }

    public IReadOnlyList<ManagedAsset> Assets { get; init; } = [];

    public required IReadOnlyList<Expression> Expressions { get; init; }

    public Hotkey? OpenSettingsHotkey { get; init; }

    public AudioSettings Audio { get; init; } = new();

    public MotionSettings Motion { get; init; } = new();

    public DisplaySettings Display { get; init; } = new();

    public static CharacterProfile CreateDefault(string name, DateTimeOffset now)
    {
        var expressionId = ExpressionId.New();
        return new CharacterProfile
        {
            ProfileId = ProfileId.New(),
            Name = name,
            CreatedAtUtc = now.ToUniversalTime(),
            UpdatedAtUtc = now.ToUniversalTime(),
            BaseExpressionId = expressionId,
            ActiveExpressionId = expressionId,
            Expressions =
            [
                new Expression
                {
                    ExpressionId = expressionId,
                    Name = "通常",
                    SortOrder = 0,
                    Hotkey = new Hotkey([HotkeyModifier.Alt], "d1"),
                },
            ],
        };
    }
}

public sealed record ManagedAsset
{
    public required AssetId AssetId { get; init; }

    public required string RelativePath { get; init; }

    public required string OriginalFileName { get; init; }

    public required string MediaType { get; init; }

    public required string Sha256 { get; init; }

    public required int PixelWidth { get; init; }

    public required int PixelHeight { get; init; }
}

public sealed record Expression
{
    public required ExpressionId ExpressionId { get; init; }

    public required string Name { get; init; }

    public required int SortOrder { get; init; }

    public ExpressionImages Images { get; init; } = new();

    public Hotkey? Hotkey { get; init; }
}

public sealed record ExpressionImages
{
    public AssetId? Normal { get; init; }

    public AssetId? MouthSmall { get; init; }

    public AssetId? MouthStandard { get; init; }

    public AssetId? MouthLarge { get; init; }

    public AssetId? EyesClosedIdle { get; init; }

    public AssetId? EyesClosedSpeaking { get; init; }

    public IEnumerable<AssetId> AssignedAssets()
    {
        AssetId?[] values =
        [
            Normal,
            MouthSmall,
            MouthStandard,
            MouthLarge,
            EyesClosedIdle,
            EyesClosedSpeaking,
        ];

        return values.Where(value => value.HasValue).Select(value => value!.Value);
    }
}

public sealed record Hotkey(IReadOnlyList<HotkeyModifier> Modifiers, string Key);

public enum HotkeyModifier
{
    Alt,
    Control,
    Shift,
    Windows,
}

public sealed record AudioSettings
{
    public AudioMode Mode { get; init; } = AudioMode.Microphone;

    public AudioEndpointSettings Microphone { get; init; } = new();

    public AudioEndpointSettings Loopback { get; init; } = new();

    public ApplicationAudioSettings Application { get; init; } = new();

    public bool AutomaticThreshold { get; init; } = true;

    public AudioThresholds Thresholds { get; init; } = new();

    public Strength Decay { get; init; } = Strength.Standard;
}

public enum AudioMode
{
    Microphone,
    Loopback,
    Application,
}

public sealed record AudioEndpointSettings
{
    public AudioEndpointSelection Selection { get; init; } = AudioEndpointSelection.SystemDefault;

    public string? EndpointId { get; init; }

    public string? DisplayName { get; init; }
}

public enum AudioEndpointSelection
{
    NotConfigured,
    SystemDefault,
    Specific,
}

public sealed record ApplicationAudioSettings
{
    public string? Identity { get; init; }

    public string? DisplayName { get; init; }
}

public sealed record AudioThresholds
{
    public double Small { get; init; } = 0.25;

    public double Standard { get; init; } = 0.50;

    public double Large { get; init; } = 0.75;
}

public sealed record MotionSettings
{
    public bool BrightnessEnabled { get; init; } = true;

    public Strength BrightnessStrength { get; init; } = Strength.Standard;

    public bool JumpEnabled { get; init; } = true;

    public Strength JumpStrength { get; init; } = Strength.Standard;

    public bool BlinkEnabled { get; init; }

    public Frequency BlinkFrequency { get; init; } = Frequency.Standard;

    public bool BreathingEnabled { get; init; } = true;

    public Strength BreathingStrength { get; init; } = Strength.Standard;

    public bool ReducedMotion { get; init; }
}

public enum Strength
{
    Small,
    Standard,
    Large,
}

public enum Frequency
{
    Low,
    Standard,
    High,
}

public sealed record DisplaySettings
{
    public BackgroundMode BackgroundMode { get; init; } = BackgroundMode.Solid;

    public string BackgroundColor { get; init; } = "#EAF5FFFF";

    public AvatarPlacement Avatar { get; init; } = new();
}

public enum BackgroundMode
{
    Solid,
    Transparent,
}

public sealed record AvatarPlacement
{
    public double OffsetX { get; init; }

    public double OffsetY { get; init; }

    public double Scale { get; init; } = 1;

    public bool Locked { get; init; }
}
