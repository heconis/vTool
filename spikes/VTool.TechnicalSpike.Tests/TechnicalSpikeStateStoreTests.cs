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

    [Fact]
    public void FailedUpdateAttemptIsReportedOnTheNextLaunch()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vtool-state-test", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "state.json");
        try
        {
            var beforeRestart = new TechnicalSpikeStateStore(path, "0.3.1");
            beforeRestart.RecordUpdateAttempt("0.3.2");

            var afterRestart = new TechnicalSpikeStateStore(path, "0.3.1");

            Assert.Null(afterRestart.Current.PendingUpdateVersion);
            Assert.Contains("アップデートできませんでした", afterRestart.Current.UpdateResultMessage);
            Assert.Contains("v0.3.1", afterRestart.Current.UpdateResultMessage);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [Fact]
    public void SuccessfulUpdateAttemptIsReportedOnTheNextLaunch()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vtool-state-test", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "state.json");
        try
        {
            var beforeRestart = new TechnicalSpikeStateStore(path, "0.3.1");
            beforeRestart.RecordUpdateAttempt("0.3.2");

            var afterRestart = new TechnicalSpikeStateStore(path, "0.3.2.0");

            Assert.Null(afterRestart.Current.PendingUpdateVersion);
            Assert.Equal("v0.3.2.0へのアップデートが完了しました。", afterRestart.Current.UpdateResultMessage);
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
