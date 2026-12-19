using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;

namespace VTool.App.Services;

// Mutations and continuations belong to the UI thread. Only repository I/O
// runs off-thread; the gate serializes writes across both documents.
internal sealed class SettingsSaveCoordinator
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IProfileRepository _profiles;
    private readonly IApplicationSettingsRepository _settings;
    private readonly RollingFileLogger _logger;
    private readonly Document<CharacterProfile> _profile;
    private readonly Document<ApplicationSettings> _application;

    public SettingsSaveCoordinator(CharacterProfile profile, ApplicationSettings settings,
        IProfileRepository profiles, IApplicationSettingsRepository application, RollingFileLogger logger)
    {
        _profile = new(profile ?? throw new ArgumentNullException(nameof(profile)));
        _application = new(settings ?? throw new ArgumentNullException(nameof(settings)));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _settings = application ?? throw new ArgumentNullException(nameof(application));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public event Action? StateChanged;
    public bool IsSaving { get; private set; }
    public bool HasSaveError => _profile.Failed || _application.Failed;
    public bool HasUnsavedChanges => _profile.Dirty || _application.Dirty;
    public CharacterProfile RenderProfile => _profile.Failed ? _profile.Saved : Profile;
    public long ProfileRevision => _profile.Revision;

    public CharacterProfile Profile
    {
        get => _profile.Current;
        set => Change(_profile, value);
    }

    public ApplicationSettings Settings
    {
        get => _application.Current;
        set => Change(_application, value);
    }

    private void Change<T>(Document<T> document, T value)
    {
        document.Current = value;
        document.Revision++;
        StateChanged?.Invoke();
    }

    public bool RestoreProfileAfterFailedSave(CharacterProfile previous, long previousRevision)
    {
        // Never discard a later edit that may depend on the failed one.
        if (_profile.Revision != previousRevision + 1) return false;

        _profile.Current = previous;
        _profile.Revision = previousRevision;
        _profile.Failed = previousRevision != _profile.SavedRevision;
        StateChanged?.Invoke();
        return true;
    }

    public async Task<bool> SaveAllAsync(CancellationToken token = default)
    {
        var profileSaved = await SaveProfileAsync(token);
        var settingsSaved = await SaveSettingsAsync(token);
        return profileSaved && settingsSaved;
    }

    public Task<bool> SaveProfileAsync(CancellationToken token = default) =>
        SaveAsync(_profile, _profiles.SaveAsync, "output.profileSaveFailed", token,
            static profile => profile with { UpdatedAtUtc = DateTimeOffset.UtcNow });

    public Task<bool> SaveSettingsAsync(CancellationToken token = default) =>
        SaveAsync(_application, _settings.SaveAsync, "output.windowSaveFailed", token);

    private async Task<bool> SaveAsync<T>(Document<T> document, Func<T, CancellationToken, Task> write,
        string errorCode, CancellationToken token, Func<T, T>? prepare = null)
    {
        await _gate.WaitAsync(token);
        try
        {
            if (!document.Dirty) return true;

            IsSaving = true;
            StateChanged?.Invoke();
            var revision = document.Revision;
            var snapshot = prepare is null ? document.Current : prepare(document.Current);
            try
            {
                await write(snapshot, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                document.Failed = true;
                _logger.Error(errorCode, $"Could not save {typeof(T).Name}.", error);
                return false;
            }

            if (document.Revision == revision) document.Current = snapshot;
            document.Saved = snapshot;
            document.SavedRevision = revision;
            document.Failed = false;
            return true;
        }
        finally
        {
            var notify = IsSaving;
            IsSaving = false;
            _gate.Release();
            if (notify) StateChanged?.Invoke();
        }
    }

    private sealed class Document<T>(T initial)
    {
        public T Current = initial;
        public T Saved = initial;
        public long Revision;
        public long SavedRevision;
        public bool Failed;
        public bool Dirty => Failed || Revision != SavedRevision;
    }
}
