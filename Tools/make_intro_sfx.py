"""
Synthesizes the intro's sound effects (all original, no samples).
Usage: python Tools/make_intro_sfx.py Assets/Audio/SFX

  TypeClick.wav     tiny terminal key click (pitch-varied in Unity)
  BootBeep.wav      short terminal beep at the start of each boot line
  GlitchHit.wav     harsh digital stutter for the warning / glitch cut
  RevealBoom.wav    low cinematic impact + rumble when the city is revealed
  NeonPowerOn.wav   neon tube ignition: stuttering buzz (matches the title flicker), then hum
  UiHover.wav       soft blip when a menu option is hovered / selected
  UiClick.wav       confirm chirp when a menu option is pressed
  RainAmbience.wav  20 s seamless loop: rain, gutters, distant city rumble
"""
import os
import sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(780)


def t_of(seconds):
    return np.arange(int(seconds * SR)) / SR


def lp(x, fc, order=2):
    return signal.sosfilt(signal.butter(order, fc, "low", fs=SR, output="sos"), x)


def hp(x, fc, order=2):
    return signal.sosfilt(signal.butter(order, fc, "high", fs=SR, output="sos"), x)


def bp(x, lo, hi, order=2):
    return signal.sosfilt(signal.butter(order, [lo, hi], "band", fs=SR, output="sos"), x)


def save(name, x, peak=0.9, stereo=False):
    x = np.asarray(x, np.float64)
    x = x / (np.max(np.abs(x)) + 1e-9) * peak
    data = (x.T if stereo else x) * 32767
    wavfile.write(os.path.join(OUT, name), SR, data.astype(np.int16))
    print(name, f"{x.shape[-1] / SR:.2f}s")


def fade(x, fin=0.002, fout=0.01):
    n = len(x)
    e = np.ones(n)
    a, b = int(fin * SR), int(fout * SR)
    if a: e[:a] = np.linspace(0, 1, a)
    if b: e[-b:] = np.minimum(e[-b:], np.linspace(1, 0, b))
    return x * e


# --- TypeClick: short filtered noise tick + tiny body ------------------------------------
t = t_of(0.035)
click = bp(rng.standard_normal(len(t)), 1800, 7000) * np.exp(-t * 260)
click += 0.4 * np.sin(2 * np.pi * 420 * t) * np.exp(-t * 180)
save("TypeClick.wav", fade(click, 0.0005, 0.005), 0.8)

# --- BootBeep: soft square beep, two quick partials --------------------------------------
t = t_of(0.09)
beep = signal.square(2 * np.pi * 1320 * t) * 0.5 + np.sin(2 * np.pi * 2640 * t) * 0.2
beep = lp(beep, 4000) * np.minimum(1, t / 0.004) * np.exp(-t * 28)
save("BootBeep.wav", fade(beep), 0.6)

# --- GlitchHit: gated bit-crushed noise + falling saw, stuttering --------------------------
t = t_of(0.5)
n = len(t)
saw = signal.sawtooth(2 * np.pi * np.cumsum(900 * np.exp(-t * 6) + 60) / SR)
noise = rng.standard_normal(n)
x = 0.6 * saw + 0.7 * noise
crush = 24                                             # sample-and-hold "bit crush"
x = np.repeat(x[::crush], crush)[:n]
x = np.round(x * 6) / 6
gate = np.zeros(n)
pos = 0
while pos < n:                                         # random stutter gate
    length = int(rng.uniform(0.012, 0.045) * SR)
    if rng.random() < 0.7:
        gate[pos:pos + length] = rng.uniform(0.5, 1.0)
    pos += length
gate[: int(0.03 * SR)] = 1.0
x = x * gate * np.exp(-t * 4.5)
x += 0.8 * np.sin(2 * np.pi * np.cumsum(140 * np.exp(-t * 9) + 45) / SR) * np.exp(-t * 7)  # low thump
save("GlitchHit.wav", fade(lp(x, 9000), 0.001, 0.05), 0.85)

# --- RevealBoom: sub drop + noisy impact + long rumble -------------------------------------
t = t_of(3.0)
n = len(t)
sub = np.sin(2 * np.pi * np.cumsum(70 * np.exp(-t * 2.2) + 32) / SR) * np.exp(-t * 1.4)
hit = lp(rng.standard_normal(n), 900) * np.exp(-t * 9) * 1.6
rumble = lp(rng.standard_normal(n), 160, 4) * np.exp(-t * 1.1) * 4
air = bp(rng.standard_normal(n), 2000, 8000) * np.exp(-t * 3) * 0.12
boom = np.tanh((sub + hit + rumble + air) * 1.4)
save("RevealBoom.wav", fade(boom, 0.002, 0.4), 0.9)

# --- NeonPowerOn: buzz gated by the title flicker pattern, then steady hum ----------------
# Title cover pattern from IntroSequence (1 = dark); buzz plays when lit (0).
PATTERN = [0, 1, 1, 0, 1, 0, 0, 1, 0, 0, 0, 0]
STEP = 0.05
t = t_of(1.6)
n = len(t)
hum = sum(signal.sawtooth(2 * np.pi * 100 * k * t + rng.random() * 6) / k for k in (1, 2, 3, 5))
hum = bp(hum, 90, 3000) + 0.25 * bp(rng.standard_normal(n), 3000, 9000)  # tube fizz
gate = np.ones(n)
for i, dark in enumerate(PATTERN):
    a, b = int(i * STEP * SR), int((i + 1) * STEP * SR)
    gate[a:b] = 0.0 if dark else 1.0
gate = lp(gate, 300)                                  # no clicks on the gate edges
level = np.where(t < len(PATTERN) * STEP, 1.0, np.exp(-(t - len(PATTERN) * STEP) * 1.6) * 0.8 + 0.2)
ignite = np.zeros(n)                                  # sparks at each switch-on
for i in range(1, len(PATTERN)):
    if PATTERN[i - 1] == 1 and PATTERN[i] == 0:
        a = int(i * STEP * SR)
        m = int(0.03 * SR)
        ignite[a:a + m] += hp(rng.standard_normal(m), 2500) * np.exp(-np.arange(m) / SR * 120)
neon = hum * gate * level * 0.6 + ignite * 0.8
save("NeonPowerOn.wav", fade(neon, 0.001, 0.25), 0.8)

# --- UiHover: short soft blip ------------------------------------------------------------
t = t_of(0.07)
f = 1500 + 500 * np.exp(-t * 60)
hover = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 55)
hover += 0.15 * bp(rng.standard_normal(len(t)), 3000, 8000) * np.exp(-t * 120)
save("UiHover.wav", fade(hover, 0.001, 0.01), 0.5)

# --- UiClick: rising two-tone chirp + glitch tick + low thump ----------------------------
t = t_of(0.32)
n = len(t)
tone = np.zeros(n)
for start, freq in ((0.0, 880), (0.06, 1320)):
    m = t >= start
    tt = t[m] - start
    tone[m] += signal.square(2 * np.pi * freq * tt) * 0.35 * np.exp(-tt * 14)
tone = lp(tone, 5000)
tick = np.repeat(rng.standard_normal(n)[::16], 16)[:n] * np.exp(-t * 60) * 0.5
thump = np.sin(2 * np.pi * np.cumsum(180 * np.exp(-t * 25) + 55) / SR) * np.exp(-t * 18) * 0.8
save("UiClick.wav", fade(tone + tick + thump, 0.001, 0.05), 0.8)

# --- RainAmbience: seamless 20 s stereo loop ------------------------------------------------
# Built in the frequency domain (spectrum-shaped noise), so the loop wraps perfectly.
L = 20 * SR
def shaped_noise(shape):
    spec = np.fft.rfft(rng.standard_normal(L))
    f = np.fft.rfftfreq(L, 1 / SR)
    return np.fft.irfft(spec * shape(f), L)

rain_shape = lambda f: np.clip(f / 400, 0, 1) * 1 / (1 + (f / 5000) ** 2) / np.sqrt(np.maximum(f, 20) / 1000)
rumble_shape = lambda f: (f > 25) / (1 + (f / 90) ** 4)
amb = []
for ch in range(2):
    rain = shaped_noise(rain_shape)
    rain /= np.std(rain)
    rumble = shaped_noise(rumble_shape)
    rumble /= np.std(rumble)
    # Drips/gutter ticks scattered through the loop (wrapping).
    drips = np.zeros(L)
    for _ in range(140):
        pos = rng.integers(0, L)
        m = int(0.02 * SR)
        d = np.sin(2 * np.pi * rng.uniform(1800, 4200) * np.arange(m) / SR) * np.exp(-np.arange(m) / SR * 260)
        idx = (np.arange(m) + pos) % L
        drips[idx] += d * rng.uniform(0.2, 1.0)
    # Slow swell so it breathes (one full cycle per loop -> seamless).
    swell = 1 + 0.18 * np.sin(2 * np.pi * (np.arange(L) / L) * 2 + ch)
    amb.append(rain * 0.55 * swell + rumble * 0.35 + drips * 0.25)
amb = np.vstack(amb)
save("RainAmbience.wav", amb, 0.7, stereo=True)
