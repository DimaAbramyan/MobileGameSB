using System;
using FMOD;
using FMODUnity;

// A stream owned exclusively by AudioVolumeService. Uses the already initialized FMOD system,
// including projects which disable Unity's audio engine. No additional audio system is created.
public sealed class BattleMusicVoice : IDisposable
{
    private FMOD.Sound sound;
    private Channel channel;
    public bool IsPlaying => channel.hasHandle() && channel.isPlaying(out bool playing) == RESULT.OK && playing;
    public float Volume { get { channel.getVolume(out float value); return value; } }
    public bool Loop { get { sound.getMode(out MODE mode); return (mode & MODE.LOOP_NORMAL) != 0; } }
    public uint Position { get { channel.getPosition(out uint position, TIMEUNIT.MS); return position; } }
    public uint Length { get { sound.getLength(out uint length, TIMEUNIT.MS); return length; } }

    public static bool TryOpen(BattleMusicTrack track, out BattleMusicVoice voice, out string reason)
    {
        voice = null;
        var result = RuntimeManager.CoreSystem.createStream(track.StreamPath, MODE.LOOP_NORMAL | MODE._2D, out FMOD.Sound stream);
        reason = result == RESULT.OK ? null : $"Cannot open battle music '{track.id}': {result}";
        if (result != RESULT.OK) { if (stream.hasHandle()) stream.release(); return false; }
        voice = new BattleMusicVoice { sound = stream };
        return true;
    }
    public bool Play(out string reason)
    {
        var result = RuntimeManager.CoreSystem.playSound(sound, default, true, out channel);
        reason = result == RESULT.OK ? null : "Cannot play battle music: " + result;
        if (result != RESULT.OK) return false;
        channel.setVolume(0f);
        channel.setPaused(false);
        return true;
    }
    public void SetVolume(float value) { if (channel.hasHandle()) channel.setVolume(value); }
    public void Dispose()
    {
        if (channel.hasHandle()) { channel.stop(); channel.clearHandle(); }
        if (sound.hasHandle()) { sound.release(); sound.clearHandle(); }
    }
}
