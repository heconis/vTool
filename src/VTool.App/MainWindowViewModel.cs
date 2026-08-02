using VTool.Core.Models;
using VTool.Core.Ports;

namespace VTool.App;

public sealed class MainWindowViewModel
{
    public MainWindowViewModel(RepositoryLoadResult<ApplicationSettings> loadResult)
    {
        ArgumentNullException.ThrowIfNull(loadResult);
        SchemaVersion = loadResult.Value.SchemaVersion;
        Status = loadResult.Source switch
        {
            RepositoryLoadSource.Primary => "保存済みの設定を読み込みました。",
            RepositoryLoadSource.Backup => "バックアップから設定を復旧しました。",
            RepositoryLoadSource.Defaults when loadResult.WasMissing => "初期設定を作成しました。",
            RepositoryLoadSource.Defaults => "設定を読み込めないため、安全な初期状態で起動しました。",
            _ => throw new ArgumentOutOfRangeException(nameof(loadResult)),
        };
    }

    public int SchemaVersion { get; }

    public string Status { get; }
}
