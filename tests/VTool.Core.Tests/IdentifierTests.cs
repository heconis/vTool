using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class IdentifierTests
{
    [Fact]
    public void Identifiers_RejectEmptyGuid()
    {
        Assert.Throws<ArgumentException>(() => new ProfileId(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new ExpressionId(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new AssetId(Guid.Empty));
    }

    [Fact]
    public void Identifiers_UseLowercaseHyphenatedUuid()
    {
        var id = new ProfileId(Guid.Parse("20B1796E-3AF0-4C0E-9043-7D216DE4D111"));

        Assert.Equal("20b1796e-3af0-4c0e-9043-7d216de4d111", id.ToString());
    }
}
