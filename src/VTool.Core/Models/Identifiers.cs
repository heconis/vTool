namespace VTool.Core.Models;

public readonly record struct ProfileId
{
    public ProfileId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Profile ID must not be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static ProfileId New() => new(Guid.NewGuid());

    public static ProfileId Parse(string value) => new(Guid.Parse(value));

    public override string ToString() => Value.ToString("D");
}

public readonly record struct ExpressionId
{
    public ExpressionId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Expression ID must not be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static ExpressionId New() => new(Guid.NewGuid());

    public static ExpressionId Parse(string value) => new(Guid.Parse(value));

    public override string ToString() => Value.ToString("D");
}

public readonly record struct AssetId
{
    public AssetId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Asset ID must not be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static AssetId New() => new(Guid.NewGuid());

    public static AssetId Parse(string value) => new(Guid.Parse(value));

    public override string ToString() => Value.ToString("D");
}
