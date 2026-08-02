namespace VTool.TechnicalSpike.Tests;

public sealed class AlphaInspectionTests
{
    [Fact]
    public void Passed_AcceptsCenteredPortraitShape()
    {
        var inspection = new AlphaInspection(0, 255, 310, 565, 0.549, 0.497, 0.83);

        Assert.True(inspection.Passed);
    }

    [Fact]
    public void Passed_RejectsHorizontallyStretchedShape()
    {
        var inspection = new AlphaInspection(0, 255, 624, 38, 16.421, 1, 0.056);

        Assert.False(inspection.Passed);
    }
}
