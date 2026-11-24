"""
Synthesizes the training arena's movement and combat sound effects (all original, no samples).
Usage: python Tools/make_combat_sfx.py Assets/Audio/SFX/Combat

  Footstep1-3.wav   boot on a metal floor: low thud, grit and a faint metallic ring (3 variations)
  Jump.wav          push-off thump and a rising whoosh
  Land.wav          heavy boot landing on metal: thud, crunch, clank
  Crouch.wav        cloth rustle and a small knee thump
  WhooshLight.wav   fast swish (punch)
  WhooshHeavy.wav   bigger swish with body (uppercut, kick)
  Backflip.wav      long spinning double whoosh
  HitPunch.wav      punchy impact: thump and crack
  HitHeavy.wav      heavy impact: deep thump, bigger crack, crunch
  HoloHit.wav       digital zap of a hologram taking a hit (layered over the impact)
  BlockRaise.wav    leather / cloth snap as the guard comes up
  BlockImpact.wav   dull, muffled thud of a hit on the guard
  LaserCharge.wav   rising whine with crackle (eye laser charging)
  LaserBeam.wav     the beam: buzzing, fluttering energy with sizzle, ignition transient and tail
  DummyKO.wav       low boom and a descending power-down sweep
  DummyReset.wav    rising digital chirps as the hologram reboots
"""
import os
import sys

import numpy as np
from scipy import signal
from scipy.io import wavfile

OUT = sys.argv[1] if len(sys.argv) > 1 else "Assets/Audio/SFX/Combat"
os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(2026)


def t_of(seconds):
    return np.arange(int(seconds * SR)) / SR


def lp(x, fc, order=2):
    return signal.sosfilt(signal.butter(order, fc, "low", fs=SR, output="sos"), x)


def hp(x, fc, order=2):
    return signal.sosfilt(signal.butter(order, fc, "high", fs=SR, output="sos"), x)


def bp(x, lo, hi, order=2):
    return signal.sosfilt(signal.butter(order, [lo, hi], "band", fs=SR, output="sos"), x)


def noise(n):
    return rng.standard_normal(n)


def env(t, attack, decay):
    """Fast attack, exponential decay."""
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-np.maximum(t - attack, 0) / decay)


def fade(x, fin=0.002, fout=0.012):
    n = len(x)
    e = np.ones(n)
    a, b = int(fin * SR), int(fout * SR)
    if a: e[:a] = np.linspace(0, 1, a)
    if b: e[-b:] = np.minimum(e[-b:], np.linspace(1, 0, b))
    return x * e


def save(name, x, peak=0.9):
    x = np.asarray(x, np.float64)
    x = fade(x / (np.max(np.abs(x)) + 1e-9) * peak)
    wavfile.write(os.path.join(OUT, name), SR, (x * 32767).astype(np.int16))
    print(name, f"{len(x) / SR:.2f}s")


def thump(t, f0, f1, decay):
    """Pitch-dropping sine body (the weight of an impact)."""
    f = f1 + (f0 - f1) * np.exp(-t / 0.03)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * env(t, 0.002, decay)


def sweep_noise(t, lo0, hi0, lo1, hi1, env_curve):
    """Band-passed noise whose band slides over time (a whoosh), done in short overlapping blocks."""
    out = np.zeros(len(t))
    n = noise(len(t))
    block = 1024
    win = np.hanning(block * 2)
    for start in range(0, len(t), block):
        k = start / max(1, len(t) - 1)
        lo, hi = lo0 + (lo1 - lo0) * k, hi0 + (hi1 - hi0) * k
        seg = n[max(0, start - block):start + block]
        if len(seg) < 16:
            continue
        y = bp(seg, lo, hi)
        w = win[:len(y)] if len(y) == len(win) else np.hanning(len(y))
        a = max(0, start - block)
        out[a:a + len(y)] += y * w
    return out * env_curve


# --- footsteps: boot on metal --------------------------------------------------------------
for i in range(3):
    t = t_of(0.18)
    body = thump(t, 140 + 15 * i, 65 + 8 * i, 0.035)
    grit = bp(noise(len(t)), 900, 4200) * env(t, 0.001, 0.018) * 0.6
    ring = (np.sin(2 * np.pi * (930 + 70 * i) * t) + 0.6 * np.sin(2 * np.pi * (1490 + 90 * i) * t)) * env(t, 0.002, 0.06) * 0.08
    save(f"Footstep{i + 1}.wav", body + grit + ring, 0.8)

# --- jump: push-off and rising whoosh ------------------------------------------------------
t = t_of(0.32)
e = np.sin(np.pi * np.clip(t / 0.32, 0, 1)) ** 1.5
save("Jump.wav", thump(t, 120, 60, 0.04) * 0.8 + sweep_noise(t, 250, 700, 900, 2600, e) * 1.4, 0.75)

# --- land: heavy boot on metal --------------------------------------------------------------
t = t_of(0.4)
land = thump(t, 110, 48, 0.08) * 1.2
land += bp(noise(len(t)), 300, 2500) * env(t, 0.001, 0.04) * 0.7
land += (np.sin(2 * np.pi * 610 * t) + 0.7 * np.sin(2 * np.pi * 1130 * t) + 0.4 * np.sin(2 * np.pi * 1870 * t)) * env(t, 0.002, 0.12) * 0.12
save("Land.wav", land, 0.9)

# --- crouch: cloth rustle and knee thump -----------------------------------------------------
t = t_of(0.2)
rustle = bp(noise(len(t)), 1500, 6000) * (np.sin(np.pi * np.clip(t / 0.2, 0, 1)) ** 2) * 0.35
save("Crouch.wav", rustle + thump(t, 100, 60, 0.03) * 0.5, 0.55)

# --- whooshes --------------------------------------------------------------------------------
t = t_of(0.2)
e = np.sin(np.pi * np.clip(t / 0.2, 0, 1)) ** 2
save("WhooshLight.wav", sweep_noise(t, 700, 1600, 1800, 5000, e), 0.7)
t = t_of(0.32)
e = np.sin(np.pi * np.clip(t / 0.32, 0, 1)) ** 1.6
heavy = sweep_noise(t, 250, 800, 900, 3200, e) + lp(noise(len(t)), 220) * e * 0.8
save("WhooshHeavy.wav", heavy, 0.8)
t = t_of(0.55)
e = np.sin(np.pi * np.clip(t / 0.275, 0, 2)) ** 2 * np.exp(-t / 0.6)          # two humps: the spin
save("Backflip.wav", sweep_noise(t, 300, 900, 700, 2400, e) + lp(noise(len(t)), 250) * e * 0.6, 0.75)

# --- impacts ---------------------------------------------------------------------------------
t = t_of(0.22)
crack = hp(noise(len(t)), 2500) * env(t, 0.0005, 0.012) * 0.9
save("HitPunch.wav", thump(t, 180, 75, 0.05) * 1.1 + crack + bp(noise(len(t)), 400, 1800) * env(t, 0.001, 0.03) * 0.5, 0.92)
t = t_of(0.38)
crack = hp(noise(len(t)), 2000) * env(t, 0.0005, 0.02) * 1.0
crunch = bp(noise(len(t)), 250, 1400) * env(t, 0.002, 0.07) * 0.7
save("HitHeavy.wav", thump(t, 160, 45, 0.1) * 1.3 + crack + crunch, 0.95)

# --- hologram zap ----------------------------------------------------------------------------
t = t_of(0.26)
f = 1400 * np.exp(-t / 0.08) + 250
sq = np.sign(np.sin(2 * np.pi * np.cumsum(f) / SR))
gate = (np.floor(t * 70) % 3 != 1).astype(float)                              # digital stutter
crushed = np.round(sq * 4) / 4
save("HoloHit.wav", crushed * gate * env(t, 0.001, 0.08) * 0.5 + hp(noise(len(t)), 5000) * env(t, 0.001, 0.03) * 0.3, 0.6)

# --- block -----------------------------------------------------------------------------------
t = t_of(0.14)
save("BlockRaise.wav", bp(noise(len(t)), 1200, 4500) * env(t, 0.004, 0.03) + thump(t, 160, 110, 0.02) * 0.3, 0.6)
t = t_of(0.28)
save("BlockImpact.wav", lp(thump(t, 130, 60, 0.07) * 1.2 + bp(noise(len(t)), 200, 900) * env(t, 0.001, 0.05), 1600), 0.85)

# --- eye laser -------------------------------------------------------------------------------
t = t_of(0.42)
f = 300 + 1700 * (t / 0.42) ** 1.7
whine = np.sin(2 * np.pi * np.cumsum(f) / SR) * (0.6 + 0.4 * np.sin(2 * np.pi * 28 * t))
crackle = np.clip(hp(noise(len(t)), 4000) * (rng.random(len(t)) < 0.004) * 6, -1, 1)
save("LaserCharge.wav", (whine * 0.8 + crackle * 0.12) * np.clip(t / 0.42, 0, 1) ** 1.2, 0.6)

t = t_of(0.8)
base = signal.sawtooth(2 * np.pi * 110 * t) + 0.6 * signal.sawtooth(2 * np.pi * 165.5 * t) + 0.4 * np.sin(2 * np.pi * 880 * t)
flutter = 0.7 + 0.3 * np.sin(2 * np.pi * 37 * t) * np.sin(2 * np.pi * 11 * t)
sizzle = hp(noise(len(t)), 3500) * 0.35
ignite = (hp(noise(len(t)), 800) + thump(t, 200, 60, 0.06) * 2) * env(t, 0.001, 0.05)
tail = np.clip((0.8 - t) / 0.22, 0, 1)                                         # the 0.2 s fade
beam = lp(base * flutter, 4500) * 0.45 + sizzle * flutter + ignite
save("LaserBeam.wav", beam * tail, 0.85)

# --- dummy -----------------------------------------------------------------------------------
t = t_of(1.0)
f = 900 * np.exp(-t / 0.35) + 60
down = signal.square(2 * np.pi * np.cumsum(f) / SR) * env(t, 0.005, 0.4) * 0.3
save("DummyKO.wav", thump(t, 120, 38, 0.25) * 1.2 + lp(noise(len(t)), 300) * env(t, 0.002, 0.3) * 0.6 + lp(down, 3000), 0.9)
t = t_of(0.55)
chirps = np.zeros(len(t))
for k, (start, freq) in enumerate(((0.0, 520), (0.12, 780), (0.24, 1040), (0.36, 1560))):
    tt = t - start
    on = (tt >= 0) & (tt < 0.1)
    chirps += np.where(on, np.sin(2 * np.pi * freq * tt) * np.exp(-np.maximum(tt, 0) / 0.05), 0)
save("DummyReset.wav", chirps * 0.6, 0.55)
