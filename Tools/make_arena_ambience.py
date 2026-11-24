"""
Synthesizes the training room's background ambience (original, no samples): a seamless 30 s stereo loop.

  TrainingRoomAmbience.wav   mains hum, ventilation hiss, the city rumbling behind thick glass with flying cars
                             passing (panned across), buzzing neon with the odd crackle, the hologram projectors'
                             soft pulsing tone, sparse data chirps from the simulation computers and the occasional
                             creak or tick in the pipes.

Seamless: noise is shaped in the frequency domain over the whole loop, every tone and wobble completes a whole
number of cycles in it, and one-off sounds wrap around the end.

Usage: python Tools/make_arena_ambience.py Assets/Audio/SFX
"""
import os
import sys

import numpy as np
from scipy.io import wavfile

OUT = sys.argv[1] if len(sys.argv) > 1 else "Assets/Audio/SFX"
os.makedirs(OUT, exist_ok=True)
SR = 44100
SECONDS = 30
L = SECONDS * SR
rng = np.random.default_rng(1780)
t = np.arange(L) / SR


def periodic(freq):
    """Snap a frequency so it completes a whole number of cycles in the loop."""
    return round(freq * SECONDS) / SECONDS


def tone(freq, phase=0.0):
    return np.sin(2 * np.pi * periodic(freq) * t + phase)


def shaped_noise(shape):
    spec = np.fft.rfft(rng.standard_normal(L))
    f = np.fft.rfftfreq(L, 1 / SR)
    x = np.fft.irfft(spec * shape(f), L)
    return x / (np.std(x) + 1e-9)


def place(track, sound, at):
    """Add a one-off sound at sample `at`, wrapping round the end of the loop."""
    idx = (np.arange(len(sound)) + at) % L
    np.add.at(track, idx, sound)


channels = []
car_events = [(rng.integers(0, L), rng.uniform(2.2, 3.6), rng.choice([-1, 1])) for _ in range(5)]
chirp_events = [(rng.integers(0, L), rng.uniform(1400, 2600)) for _ in range(12)]
creak_events = [rng.integers(0, L) for _ in range(4)]
crackle_events = [rng.integers(0, L) for _ in range(9)]

for ch in range(2):
    side = -1 if ch == 0 else 1
    out = np.zeros(L)

    # Mains hum (50 Hz and harmonics), the two sides a hair apart so it beats slowly.
    hum = sum(a * tone(f * (1.0 + 0.0007 * side), ph) for f, a, ph in ((50, 1.0, 0.0), (100, 0.6, 1.0), (150, 0.35, 2.0), (250, 0.15, 0.5)))
    out += hum * 0.10

    # Ventilation: soft band of air noise, breathing slowly.
    air = shaped_noise(lambda f: np.clip(f / 150, 0, 1) / (1 + (f / 1400) ** 2))
    out += air * 0.06 * (1 + 0.15 * tone(1 / 15, ch))

    # The city behind thick glass: a low rumble.
    rumble = shaped_noise(lambda f: (f > 20) / (1 + (f / 110) ** 4))
    out += rumble * 0.16

    # Flying cars passing outside: muffled swells with a falling engine whine, panned across.
    for at, dur, direction in car_events:
        n = int(dur * SR)
        tt = np.arange(n) / SR
        k = tt / dur
        swell = np.sin(np.pi * k) ** 2
        pan = 0.5 + 0.5 * direction * side * (2 * k - 1)          # sweeps from one side to the other
        body = np.convolve(rng.standard_normal(n), np.ones(60) / 60, mode="same")   # muffled whoosh
        whine = np.sin(2 * np.pi * np.cumsum(420 - 160 * k) / SR) * 0.25
        place(out, (body * 1.6 + whine) * swell * pan * 0.35, int(at))

    # Neon buzz: 120 Hz with odd harmonics, faint, with a few crackles.
    buzz = sum(tone(120 * h, h) / h for h in (1, 3, 5, 7))
    out += buzz * 0.025 * (0.85 + 0.15 * tone(1 / 6, ch))
    for at in crackle_events:
        n = int(0.12 * SR)
        gate = (rng.random(n) < 0.06).astype(float)
        place(out, rng.standard_normal(n) * gate * 0.25 * (side * 0.3 + 0.7), int(at))

    # Hologram projectors: a soft high tone pulsing slowly.
    holo = (tone(880, ch) + 0.5 * tone(1320, ch + 1)) * (0.5 + 0.5 * tone(1 / 3, ch))
    out += holo * 0.012

    # Data chirps from the simulation computers (mostly on one side each).
    for i, (at, freq) in enumerate(chirp_events):
        if (i % 2 == 0) != (ch == 0) and i % 3:
            continue
        n = int(0.07 * SR)
        tt = np.arange(n) / SR
        chirp = np.sin(2 * np.pi * freq * tt) * np.exp(-tt / 0.02)
        place(out, chirp * 0.07, int(at))

    # Pipes: an occasional creak or metallic tick.
    for at in creak_events:
        n = int(0.5 * SR)
        tt = np.arange(n) / SR
        creak = np.sin(2 * np.pi * np.cumsum(180 + 60 * np.sin(2 * np.pi * 3 * tt)) / SR) * np.exp(-tt / 0.18)
        tick = (np.sin(2 * np.pi * 1700 * tt) + 0.5 * np.sin(2 * np.pi * 2900 * tt)) * np.exp(-tt / 0.03)
        place(out, (creak * 0.05 + tick * 0.08) * (0.6 if side < 0 else 1.0), int(at))

    channels.append(out)

stereo = np.vstack(channels)
stereo = stereo / (np.max(np.abs(stereo)) + 1e-9) * 0.7
wavfile.write(os.path.join(OUT, "TrainingRoomAmbience.wav"), SR, (stereo.T * 32767).astype(np.int16))
print("TrainingRoomAmbience.wav", f"{SECONDS} s stereo loop")
