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
    public void SelectMode_AllowsApplicationAudio()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);

        var updated = AudioSettingsEditor.SelectMode(profile, AudioMode.Application);

        Assert.Equal(AudioMode.Application, updated.Audio.Mode);
    }

    [Fact]
    public void SelectApplication_PersistsIdentityAndDisplayName()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var source = new ApplicationAudioSource("discord", "Discord");

        var updated = AudioSettingsEditor.SelectApplication(profile, source);

        Assert.Equal("discord", updated.Audio.Application.Identity);
        Assert.Equal("Discord", updated.Audio.Application.DisplayName);
    }

    [Fact]
    public void SetThresholds_PersistsOrderedValuesAndMode()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var thresholds = new AudioThresholds { Small = 0.1, Standard = 0.4, Large = 0.8 };

        var updated = AudioSettingsEditor.SetThresholds(profile, thresholds, automatic: false);

        Assert.Equal(thresholds, updated.Audio.Thresholds);
        Assert.False(updated.Audio.AutomaticThreshold);
    }

    [Fact]
    public void SetThresholds_RejectsUnorderedValues()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var thresholds = new AudioThresholds { Small = 0.6, Standard = 0.4, Large = 0.8 };

        Assert.Throws<ArgumentException>(() =>
            AudioSettingsEditor.SetThresholds(profile, thresholds, automatic: false));
    }
}
