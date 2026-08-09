namespace VTool.Core.Models;

public static class AudioSettingsEditor
{
    public static CharacterProfile SelectMode(CharacterProfile profile, AudioMode mode)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with { Audio = profile.Audio with { Mode = mode } };
    }

    public static CharacterProfile SelectMicrophone(CharacterProfile profile, AudioInputDevice? device)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            Audio = profile.Audio with { Microphone = CreateEndpoint(device) },
        };
    }

    public static CharacterProfile SelectLoopback(CharacterProfile profile, AudioInputDevice? device)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            Audio = profile.Audio with { Loopback = CreateEndpoint(device) },
        };
    }

    public static CharacterProfile SelectApplication(CharacterProfile profile, ApplicationAudioSource? source)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            Audio = profile.Audio with
            {
                Application = source is null
                    ? new ApplicationAudioSettings()
                    : new ApplicationAudioSettings
                    {
                        Identity = source.Identity,
                        DisplayName = source.DisplayName,
                    },
            },
        };
    }

    public static CharacterProfile SetThresholds(
        CharacterProfile profile,
        AudioThresholds thresholds,
        bool automatic)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(thresholds);
        if (thresholds.Small is < 0 or > 1
            || thresholds.Standard < thresholds.Small
            || thresholds.Standard > 1
            || thresholds.Large < thresholds.Standard
            || thresholds.Large > 1)
        {
            throw new ArgumentException("Audio thresholds must be ordered values from 0 to 1.", nameof(thresholds));
        }

        return profile with
        {
            Audio = profile.Audio with
            {
                AutomaticThreshold = automatic,
                Thresholds = thresholds,
            },
        };
    }

    private static AudioEndpointSettings CreateEndpoint(AudioInputDevice? device) => device is null
        ? new AudioEndpointSettings { Selection = AudioEndpointSelection.NotConfigured }
        : new AudioEndpointSettings
        {
            Selection = device.IsSystemDefault
                ? AudioEndpointSelection.SystemDefault
                : AudioEndpointSelection.Specific,
            EndpointId = device.IsSystemDefault ? null : device.EndpointId,
            DisplayName = device.DisplayName,
        };
}
