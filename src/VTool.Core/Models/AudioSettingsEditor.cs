namespace VTool.Core.Models;

public static class AudioSettingsEditor
{
    public static CharacterProfile SelectMode(CharacterProfile profile, AudioMode mode)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (mode == AudioMode.Application)
        {
            throw new ArgumentException("Application audio is not available yet.", nameof(mode));
        }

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
