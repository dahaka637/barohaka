using Barohaka.Platform;
using Barotrauma;
using Barotrauma.Sounds;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// The tube's power-up whine and power-down click, files of the package (content/sounds, made by tools/sounds), in the
/// game's interface sound category (its volume applies). Loaded ahead of the first switch: the game decodes an ogg in the
/// background and a sound played meanwhile is silent, so one asked for while decoding plays once ready (within a second).
/// </summary>
internal sealed class SwitchSound : IDisposable
{
    private const double PendingSeconds = 1;
    private const float Volume = 0.6f;

    private Sound? powerOn, powerOff, pending;
    private double pendingUntil;
    private bool tried;

    /// <summary>Loads the sounds once the game's sound is up, and plays one still waiting for its decoding.</summary>
    public void Update(double now)
    {
        if (!tried && GameMain.SoundManager is { Disabled: false } sounds)
        {
            tried = true;
            powerOn = Load(sounds, "nightvision_on");
            powerOff = Load(sounds, "nightvision_off");
        }
        if (pending is null)
        {
            return;
        }
        if (now > pendingUntil)
        {
            pending = null;
        }
        else if (!pending.Loading)
        {
            pending.Play(Volume, SoundManager.SoundCategoryUi);
            pending = null;
        }
    }

    public void Play(bool on, double now)
    {
        Sound? sound = on ? powerOn : powerOff;
        pending = null;
        if (sound is { Loading: true })
        {
            (pending, pendingUntil) = (sound, now + PendingSeconds);
            return;
        }
        sound?.Play(Volume, SoundManager.SoundCategoryUi);
    }

    public void Dispose()
    {
        powerOn?.Dispose();
        powerOff?.Dispose();
        powerOn = powerOff = pending = null;
        tried = false;
    }

    private static Sound? Load(SoundManager sounds, string name)
    {
        try
        {
            return ModFolder.PackageFile(typeof(SwitchSound).Assembly, Path.Combine("sounds", name + ".ogg")) is { } file ? sounds.LoadSound(file) : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null; // the switch stays silent
        }
    }
}
