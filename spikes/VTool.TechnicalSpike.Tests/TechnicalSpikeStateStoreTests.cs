using System.IO;

namespace VTool.TechnicalSpike.Tests;

public sealed class TechnicalSpikeStateStoreTests
{
    [Fact]
    public void StateSurvivesANewStoreInstance()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vtool-state-test", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "state.json");
        try
        {
            var beforeUpdate = new TechnicalSpikeStateStore(path);
            beforeUpdate.SaveUserValue("更新後も残す値");

            var afterUpdate = new TechnicalSpikeStateStore(path);

            Assert.Equal(beforeUpdate.Current.PersistenceMarker, afterUpdate.Current.PersistenceMarker);
            Assert.Equal("更新後も残す値", afterUpdate.Current.UserValue);
            Assert.Equal(2, afterUpdate.Current.LaunchCount);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
