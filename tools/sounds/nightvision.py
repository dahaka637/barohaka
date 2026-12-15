"""Synthesises the night vision switch sounds (an image intensifier's power-up whine and its power-down), mono 44.1 kHz.

Original sounds made from scratch for Barohaka: a switch click, then the tube's high whine sweeping up as it charges (on)
or falling away (off). Written as WAV; tools/sounds/build.sh encodes them to Ogg Vorbis for the game.
Usage: python3 nightvision.py <output directory>
"""
import math, random, struct, sys, wave

RATE = 44100


def click(samples, at, strength):
    """A short switch click: a damped noise burst and a dry tick."""
    rng = random.Random(7)
    for i in range(int(0.014 * RATE)):
        t = i / RATE
        noise = (rng.random() * 2 - 1) * math.exp(-t / 0.0025)
        tick = math.sin(2 * math.pi * 2300 * t) * math.exp(-t / 0.004)
        samples[at + i] += strength * (0.55 * noise + 0.45 * tick)


def whine(samples, start, duration, frequency, amplitude):
    """A tone whose frequency and amplitude follow the given functions of time, with a faint second harmonic and flutter."""
    phase = 0.0
    for i in range(int(duration * RATE)):
        t = i / RATE
        f = frequency(t)
        phase += 2 * math.pi * f / RATE
        a = amplitude(t) * (1 + 0.04 * math.sin(2 * math.pi * 31 * t))
        samples[start + i] += a * (math.sin(phase) + 0.14 * math.sin(2 * phase) + 0.05 * math.sin(3 * phase))


def smooth(edge0, edge1, x):
    x = min(max((x - edge0) / (edge1 - edge0), 0.0), 1.0)
    return x * x * (3 - 2 * x)


def power_on():
    samples = [0.0] * int(1.25 * RATE)
    click(samples, 0, 0.9)
    whine(samples, int(0.02 * RATE), 1.2,
          lambda t: 900 + 6900 * (1 - math.exp(-t / 0.3)),
          lambda t: 0.32 * smooth(0.0, 0.06, t) * (1 - smooth(0.7, 1.2, t)))
    return samples


def power_off():
    samples = [0.0] * int(0.6 * RATE)
    click(samples, 0, 0.8)
    whine(samples, int(0.01 * RATE), 0.55,
          lambda t: 400 + 7400 * math.exp(-t / 0.16),
          lambda t: 0.3 * smooth(0.0, 0.01, t) * math.exp(-t / 0.2))
    return samples


def write(path, samples):
    peak = max(abs(s) for s in samples) or 1.0
    scale = 0.7 / peak  # about -3 dBFS
    with wave.open(path, "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s * scale)) * 32767)) for s in samples))


if __name__ == "__main__":
    folder = sys.argv[1]
    write(f"{folder}/nightvision_on.wav", power_on())
    write(f"{folder}/nightvision_off.wav", power_off())
