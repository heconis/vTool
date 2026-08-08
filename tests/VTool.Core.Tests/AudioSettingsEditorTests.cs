using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class AudioSettingsEditorTests
{
    [Fact]
    public void SelectMode_PreservesEachModeEndpoint()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var microphone = new AudioInputDevice("mic", "マイク", false);
        var speaker = new AudioInputDevice("speaker", "スピーカー", false);
        profile = AudioSettingsEditor.SelectMicrophone(profile, microphone);
        profile = AudioSettingsEditor.SelectLoopback(profile, speaker);

        var updated = AudioSettingsEditor.SelectMode(profile, AudioMode.Loopback);

        Assert.Equal(AudioMode.Loopback, updated.Audio.Mode);
        Assert.Equal("mic", updated.Audio.Microphone.EndpointId);
        Assert.Equal("speaker", updated.Audio.Loopback.EndpointId);
    }

    [Fact]
    public void SelectEndpoint_StoresSystemDefaultWithoutFixedId()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var device = new AudioInputDevice("current-default", "既定のスピーカー", true);

        var updated = AudioSettingsEditor.SelectLoopback(profile, device);

        Assert.Equal(AudioEndpointSelection.SystemDefault, updated.Audio.Loopback.Selection);
        Assert.Null(updated.Audio.Loopback.EndpointId);
        Assert.Equal("既定のスピーカー", updated.Audio.Loopback.DisplayName);
    }

    [Fact]
    public void SelectMode_RejectsUnverifiedApplicationAudio()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);

        Assert.Throws<ArgumentException>(() =>
            AudioSettingsEditor.SelectMode(profile, AudioMode.Application));
    }
}
