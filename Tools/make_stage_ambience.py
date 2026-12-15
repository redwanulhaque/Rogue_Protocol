"""
Synthesizes the background ambience of campaign stages 2-6 (original, no samples): seamless 30 s stereo loops,
each matching its stage's art. (Stage 1 uses RainAmbience.wav.)

  Stage2Ambience.wav   rainy crossing: rain, wet traffic passing, the monorail overhead, neon buzz
  Stage3Ambience.wav   flooded reactor: falling water, the machine's throbbing core, drips and metal groans
  Stage4Ambience.wav   underground works: big fans, steam bursts, electric sparks, distant clanks
  Stage5Ambience.wav   rooftop: gusting wind, light rain, flying cars, distant thunder
  Stage6Ambience.wav   harbour: water lapping at the dock, light rain, boat engines, a far ship's horn

Seamless the same way as make_arena_ambience.py: noise is shaped over the whole loop, tones complete whole cycles,
and one-off sounds wrap around the end. All sound as loud as
RainAmbience.wav, or as near as they can without clipping.

Usage: python Tools/make_stage_ambience.py Assets/Audio/SFX
"""
import os
import sys

import numpy as np
from scipy.io import wavfile

OUT = sys.argv[1] if len(sys.argv) > 1 else "Assets/Audio/SFX"
SR = 44100
SECONDS = 30
L = SECONDS * SR
t = np.arange(L) / SR
FREQS = np.fft.rfftfreq(L, 1 / SR)
rng = np.random.default_rng(2780)


def tone(freq, phase=0.0):
    """A sine snapped to a whole number of cycles in the loop."""
    return np.sin(2 * np.pi * round(freq * SECONDS) / SECONDS * t + phase)


def noise(low, high, n=L):
    """Unit-loudness noise between two soft cutoffs."""
    f = FREQS if n == L else np.fft.rfftfreq(n, 1 / SR)
    shape = (f / low) ** 2 / (1 + (f / low) ** 2) / (1 + (f / high) ** 2)
    x = np.fft.irfft(np.fft.rfft(rng.standard_normal(n)) * shape, n)
    return x / (np.std(x) + 1e-9)


def wide(low, high):
    """Stereo noise: a shared middle plus a different layer on each side."""
    mid = noise(low, high)
    return np.vstack([0.6 * mid + 0.8 * noise(low, high) for _ in range(2)])


def swell(rate, depth, phase=0.0):
    """A slow, uneven rise and fall around 1."""
    return 1 + depth * (0.6 * tone(rate, phase) + 0.4 * tone(rate * 2.3, phase * 1.7 + 1))


def place(track, sound, at, pan=0.0):
    """Add a one-off at `at` seconds, wrapping round the end. pan: -1 left .. 1 right (a number or a curve)."""
    idx = (np.arange(len(sound)) + int(at * SR)) % L
    track[0, idx] += sound * np.sqrt((1 - pan) / 2)
    track[1, idx] += sound * np.sqrt((1 + pan) / 2)


def spread(count, jitter=0.35):
    """`count` times over the loop, roughly even so they never bunch up."""
    gap = SECONDS / count
    return [(i + 0.5 + rng.uniform(-jitter, jitter)) * gap for i in range(count)]


def bell(n):
    return np.sin(np.pi * np.arange(n) / n) ** 2


def rain(level, drops):
    out = wide(900, 7000) * level * swell(1 / 15, 0.12)
    for at in rng.uniform(0, SECONDS, drops):
        n = int(0.03 * SR)
        tt = np.arange(n) / SR
        drop = np.sin(2 * np.pi * rng.uniform(1500, 4500) * tt) * np.exp(-tt / 0.004)
        place(out, drop * level * rng.uniform(0.5, 2.5), at, rng.uniform(-0.9, 0.9))
    return out


def passing(out, at, seconds, low, high, level, whine=0.0):
    """Something driving or flying past, from one side to the other."""
    n = int(seconds * SR)
    k = np.arange(n) / n
    body = noise(low, high, n) + whine * np.sin(2 * np.pi * np.cumsum(330 - 120 * k) / SR)
    place(out, body * bell(n) * level, at, rng.choice([-1, 1]) * (1.8 * k - 0.9))


def clank(out, at, base, level):
    """A distant piece of metal: inharmonic partials with a soft echo."""
    n = int(1.6 * SR)
    tt = np.arange(n) / SR
    hit = sum(np.sin(2 * np.pi * base * r * tt) * np.exp(-tt * (2.5 + r)) / r for r in (1, 2.76, 5.4))
    hit *= np.minimum(tt / 0.004, 1) * np.minimum((1.6 - tt) / 0.2, 1)
    pan = rng.uniform(-0.7, 0.7)
    for i in range(3):
        place(out, hit * level * 0.4 ** i, at + 0.23 * i, pan * (-1) ** i)


def street():
    out = rain(0.10, 900) + wide(25, 130) * 0.10
    for at in spread(6):
        passing(out, at, rng.uniform(2.5, 4), 250, 1800, 0.10)
    n = int(7 * SR)                                              # the monorail: rumble with the beat of its joints
    tt = np.arange(n) / SR
    train = noise(40, 320, n) * (1 + 0.5 * np.sin(2 * np.pi * 3.2 * tt) ** 8) + 0.25 * np.sin(2 * np.pi * 210 * tt)
    place(out, train * bell(n) * 0.16, 11, 1.4 * np.arange(n) / n - 0.7)
    return out + sum(tone(120 * h, h) / h for h in (1, 3, 5)) * 0.008


def reactor():
    out = np.vstack([noise(180, 2600) * swell(1 / 10, 0.15, ch) for ch in range(2)]) * 0.10     # falling water
    out += wide(25, 120) * 0.10
    out += (tone(48) + 0.6 * tone(96, 1) + 0.25 * tone(144, 2)) * 0.11 * (0.55 + 0.45 * tone(0.5))   # the core
    for at in rng.uniform(0, SECONDS, 26):
        n = int(0.25 * SR)
        tt = np.arange(n) / SR
        f = rng.uniform(500, 1100) * (1 + 0.6 * (1 - np.exp(-tt / 0.03)))
        drip = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt / 0.035) * np.minimum(tt / 0.002, 1)
        pan = rng.uniform(-0.8, 0.8)
        place(out, drip * 0.10, at, pan)
        place(out, drip * 0.035, at + 0.19, -pan)
    for at in spread(3):
        n = int(3 * SR)
        tt = np.arange(n) / SR
        f = 75 + 14 * np.sin(2 * np.pi * 0.4 * tt) + 4 * np.sin(2 * np.pi * 2.1 * tt)
        ph = 2 * np.pi * np.cumsum(f) / SR
        place(out, (np.sin(ph) + 0.5 * np.sin(2.7 * ph)) * bell(n) * 0.09, at, rng.uniform(-0.5, 0.5))
    return out


def works():
    out = np.vstack([noise(70, 750) * (1 + 0.35 * tone(4.2 + 0.5 * ch, ch)) for ch in range(2)]) * 0.12   # fans
    out += (tone(50) + 0.6 * tone(100, 1) + 0.2 * tone(200, 2)) * 0.06 + wide(25, 110) * 0.09
    for at in spread(5):
        seconds = rng.uniform(1.4, 2.6)
        n = int(seconds * SR)
        tt = np.arange(n) / SR
        shape = np.minimum(tt / 0.15, 1) * np.exp(-tt / 0.7) * np.minimum((seconds - tt) / 0.3, 1)
        place(out, noise(1400, 6500, n) * shape * 0.13, at, rng.choice([-0.6, 0.6]))                   # steam
    for at in spread(6):
        n = int(0.35 * SR)
        gate = np.convolve(rng.random(n) < 0.004, np.exp(-np.arange(200) / 40), mode="full")[:n]
        place(out, noise(1500, 9000, n) * gate * 0.045, at, rng.uniform(-0.6, 0.6))                     # sparks
    for at in spread(4):
        clank(out, at, rng.uniform(170, 320), 0.06)
    return out


def rooftop():
    out = rain(0.045, 350) + wide(25, 120) * 0.08
    for ch in range(2):
        out[ch] += noise(90, 520) * 0.14 * swell(1 / 10, 0.45, ch * 0.8)                                # wind
        out[ch] += noise(500, 1100) * 0.035 * np.clip(swell(1 / 7.5, 0.9, ch * 0.8), 0, None)           # its whistle
    for at in spread(6):
        passing(out, at, rng.uniform(2.5, 4.5), 120, 900, 0.10, whine=0.35)
    n = int(7 * SR)
    tt = np.arange(n) / SR
    roll = (1 - np.exp(-tt / 0.25)) * np.exp(-tt / 1.8) * (1 + 0.5 * np.sin(2 * np.pi * 1.3 * tt) ** 2)
    place(out, noise(30, 170, n) * roll * np.minimum((7 - tt) / 1.0, 1) * 0.30, 18, -0.3)               # thunder
    return out


def harbour():
    out = rain(0.04, 350) + wide(25, 130) * 0.08
    for at in spread(13, 0.3):
        n = int(rng.uniform(2.2, 3.4) * SR)
        place(out, noise(220, 1500, n) * bell(n) * rng.uniform(0.07, 0.13), at, rng.uniform(-0.8, 0.8))  # waves
    chug = sum(tone(34 * h, h) / h for h in (1, 2, 3, 4)) * (0.7 + 0.3 * tone(5.6))
    out += np.vstack([chug * swell(1 / 15, 0.5, 0), chug * swell(1 / 15, 0.5, 2.5)]) * 0.045            # boats
    for at in spread(2):
        passing(out, at, 4, 120, 900, 0.07, whine=0.3)
    n = int(4.5 * SR)
    tt = np.arange(n) / SR
    horn = sum(np.sin(2 * np.pi * f * tt) * a for f, a in ((98, 1), (147, 0.6), (196, 0.5), (294, 0.25)))
    horn *= np.minimum(tt / 0.5, 1) * np.clip((4.5 - tt) / 1.5, 0, 1)
    for i in range(3):
        place(out, horn * 0.06 * 0.4 ** i, 21 + 0.6 * i, 0.4 * (-1) ** i)
    for at in spread(2):
        clank(out, at, 420, 0.025)                                                                      # a buoy
    return out


def filtered(track, gain):
    return np.fft.irfft(np.fft.rfft(track) * gain(np.fft.rfftfreq(track.shape[-1], 1 / SR)), track.shape[-1])


def ear(f):
    """A-weighting: how loud the ear finds each frequency."""
    f2 = f ** 2
    return 1.26 * 12194 ** 2 * f2 ** 2 / ((f2 + 20.6 ** 2) * np.sqrt((f2 + 107.7 ** 2) * (f2 + 737.9 ** 2)) * (f2 + 12194 ** 2))


_, reference = wavfile.read(os.path.join(OUT, "RainAmbience.wav"))
loudness = np.std(filtered(reference.T / 32768, ear))
for number, make in ((2, street), (3, reactor), (4, works), (5, rooftop), (6, harbour)):
    # Bass turned down: small speakers cannot play it, and it would leave no room for the rest.
    track = filtered(make(), lambda f: (f > 20) * (0.3 + 0.7 * (f / 200) ** 2 / (1 + (f / 200) ** 2)))
    track *= loudness / np.std(filtered(track, ear))
    peak = np.max(np.abs(track))
    track *= min(1, 0.9 / peak)
    name = f"Stage{number}Ambience.wav"
    wavfile.write(os.path.join(OUT, name), SR, (track.T * 32767).astype(np.int16))
    seam = np.max(np.abs(track[:, 0] - track[:, -1]))
    print(f"{name}  heard loudness {np.std(filtered(track, ear)) / loudness:.0%} of the rain's, "
          f"peak {peak:.2f} -> {np.max(np.abs(track)):.2f}, loop seam {seam:.3f} "
          f"(largest normal step {np.max(np.abs(np.diff(track))):.3f})")
