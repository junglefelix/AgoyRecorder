using NAudio.CoreAudioApi;

namespace AgoyRecorder.Core.Audio;

public enum AudioKind
{
    /// <summary>What the computer plays, captured from an output device.</summary>
    Computer,
    Microphone
}

/// <summary>A device the user picked. The name is kept for messages and in case the id changes.</summary>
public sealed record DeviceChoice(string Id, string Name);

/// <param name="Device">The device to use, or null to follow the Windows default.</param>
public sealed record AudioInput(AudioKind Kind, DeviceChoice? Device = null);

public sealed record AudioDevice(string Id, string Name, bool IsDefault)
{
    public bool Matches(DeviceChoice choice) => Id == choice.Id || Name == choice.Name;
    public DeviceChoice AsChoice() => new(Id, Name);
}

public static class AudioDevices
{
    public static IReadOnlyList<AudioDevice> List(AudioKind kind)
    {
        var flow = Flow(kind);
        using var devices = new MMDeviceEnumerator();
        string? chosen = devices.TryGetDefaultAudioEndpoint(flow, Role.Console, out var d) ? d.ID : null;
        return devices.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .Select(x => new AudioDevice(x.ID, x.FriendlyName, x.ID == chosen))
            .ToList();
    }

    internal static DataFlow Flow(AudioKind kind) => kind == AudioKind.Computer ? DataFlow.Render : DataFlow.Capture;
}
