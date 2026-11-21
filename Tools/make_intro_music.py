"""
Original intro loop for Rogue Protocol: slowed, heavy, dark (style: slowed hard-techno / darkwave).
100 BPM, A minor, 16 bars (38.4 s), seamless: note tails and reverb wrap around the loop point.

Layers: distorted kick (tuned to A), off-beat rolling sub bass, detuned dark pad that pumps
with the kick, a slowed formant lead in the second half, off-beat hats, a big clap, and a
quiet rain bed. Usage: python make_music.py out.wav [seed]
"""
import sys
import numpy as np
from scipy import signal
from scipy.io import wavfile

OUT = sys.argv[1]
rng = np.random.default_rng(int(sys.argv[2]) if len(sys.argv) > 2 else 2099)

SR = 44100
BPM = 100
BEAT = 60 / BPM
BAR = 4 * BEAT
BARS = 16
L = int(round(BARS * BAR * SR))
t_all = np.arange(L) / SR

A1 = 55.0
def hz(semis_from_a1):
    return A1 * 2 ** (semis_from_a1 / 12)


def bus():
    return np.zeros((2, L))


def add(buf, x, start, gain=1.0, pan=0.0):
    """Add mono or stereo x at time `start` (seconds), wrapping past the loop end."""
    if x.ndim == 1:
        l, r = np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)
        x = np.vstack([x * l * 1.414, x * r * 1.414])
    i = int(round(start * SR)) % L
    n = x.shape[1]
    idx = (np.arange(n) + i) % L
    np.add.at(buf, (slice(None), idx), x * gain)


def lowpass(x, fc, order=2):
    sos = signal.butter(order, min(fc, SR * 0.45), "low", fs=SR, output="sos")
    return signal.sosfilt(sos, x, axis=-1)


def highpass(x, fc, order=2):
    sos = signal.butter(order, fc, "high", fs=SR, output="sos")
    return signal.sosfilt(sos, x, axis=-1)


def bandpass(x, lo, hi, order=2):
    sos = signal.butter(order, [lo, hi], "band", fs=SR, output="sos")
    return signal.sosfilt(sos, x, axis=-1)


def saw(freq, n, phase=0.0):
    ph = (phase + np.cumsum(np.full(n, freq) if np.isscalar(freq) else freq) / SR) % 1.0
    return 2 * ph - 1


def env_adsr(n, a, d, s, r, hold):
    t = np.arange(n) / SR
    e = np.where(t < a, t / max(a, 1e-4), 1.0)
    e = np.where((t >= a) & (t < a + d), 1 - (1 - s) * (t - a) / d, e)
    e = np.where((t >= a + d) & (t < hold), s, e)
    e = np.where(t >= hold, s * np.exp(-(t - hold) / max(r, 1e-4) * 3), e)
    return e


def circ_reverb(x, seconds, decay, brightness, seed):
    """Circular convolution with a noise impulse response -> reverb that wraps seamlessly."""
    r = np.random.default_rng(seed)
    n = int(seconds * SR)
    t = np.arange(n) / SR
    out = []
    for ch in range(2):
        ir = r.standard_normal(n) * np.exp(-t * decay)
        ir = lowpass(ir, brightness)
        ir[: int(0.012 * SR)] = 0  # pre-delay
        ir /= np.sqrt(np.sum(ir ** 2))
        irL = np.zeros(L); irL[:n] = ir
        out.append(np.real(np.fft.ifft(np.fft.fft(x[ch]) * np.fft.fft(irL))))
    return np.vstack(out)


def circ_delay(x, seconds, feedback, taps=5, pingpong=True):
    out = np.zeros_like(x)
    d = int(seconds * SR)
    for k in range(1, taps + 1):
        tap = np.roll(x, d * k, axis=1) * feedback ** (k - 1)
        if pingpong and k % 2 == 1:
            tap = tap[::-1]
        out += tap
    return out


beat_times = np.arange(BARS * 4) * BEAT
bar_of = lambda b: b // 4

# --- arrangement -------------------------------------------------------------------------
# Kick everywhere except a breath at the end of each 8-bar phrase.
kick_beats = [b for b in range(BARS * 4) if not (b % 32 in (30, 31))]
# Chord roots (semitones from A1), two bars each: Am  F  C  G | Am  F  Dm  E
ROOTS = [0, -4, 3, -2, 0, -4, 5, 7]
CHORDS = {  # pad voicings, semitones from A1
    0: [24, 27, 31, 36], -4: [20, 24, 27, 32], 3: [22, 27, 31, 34], -2: [22, 26, 29, 34],
    5: [20, 24, 29, 32], 7: [23, 26, 31, 35],
}

# --- sidechain curve (pump on every kick) ---------------------------------------------
duck = np.ones(L)
for b in kick_beats:
    i = int(b * BEAT * SR)
    n = int(BEAT * SR)
    tt = np.arange(n) / SR
    idx = (np.arange(n) + i) % L
    duck[idx] = np.minimum(duck[idx], 1 - 0.72 * np.exp(-tt * 9))

# --- kick -------------------------------------------------------------------------------
def make_kick():
    n = int(0.62 * SR)
    t = np.arange(n) / SR
    f = A1 + 190 * np.exp(-t * 30) + 40 * np.exp(-t * 9)
    body = np.sin(2 * np.pi * np.cumsum(f) / SR)
    amp = np.exp(-t * 4.2) * np.clip(t / 0.002, 0, 1)
    k = np.tanh(body * amp * 7.0)                  # the hard, distorted tail
    k = lowpass(k, 3800)
    click = rng.standard_normal(n) * np.exp(-t * 900) * 0.6
    k = k * 0.85 + highpass(click, 2500)
    k *= np.clip((0.62 - t) / 0.06, 0, 1)          # tidy fade
    return k

kick = make_kick()
drums = bus()
for b in kick_beats:
    add(drums, kick, b * BEAT, 0.45)

# --- clap on 2 and 4 ---------------------------------------------------------------------
def make_clap():
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    e = sum(np.exp(-np.clip(t - o, 0, None) * 60) * (t >= o) for o in (0, 0.011, 0.022))
    e += 0.4 * np.exp(-np.clip(t - 0.03, 0, None) * 14) * (t >= 0.03)
    return bandpass(rng.standard_normal(n), 900, 4500) * e

clap = make_clap()
claps = bus()
for b in range(BARS * 4):
    if b % 4 in (1, 3) and b in kick_beats:
        add(claps, clap, b * BEAT, 0.6)

# --- off-beat hats (from bar 3) --------------------------------------------------------
hat_n = int(0.09 * SR)
hats = bus()
for b in range(8, BARS * 4):
    if b not in kick_beats: continue
    h = highpass(rng.standard_normal(hat_n), 7000) * np.exp(-np.arange(hat_n) / SR * 45)
    add(hats, h, (b + 0.5) * BEAT, 0.16, pan=0.25 if b % 2 else -0.25)
    if b % 2:  # ghost 16th
        add(hats, h * 0.5, (b + 0.75) * BEAT, 0.08, pan=-0.3)

# --- rolling sub bass: off-beat 8ths + a 16th pickup ------------------------------------
bass = bus()
for b in range(BARS * 4):
    root = ROOTS[bar_of(b) // 2]
    for off, vel in ((0.5, 1.0), (0.75, 0.6)):
        n = int(0.24 * SR)
        f = hz(root + 12)
        x = 0.6 * saw(f, n) + 0.8 * np.sin(2 * np.pi * f / 2 * np.arange(n) / SR)
        x = lowpass(x, 420) * env_adsr(n, 0.004, 0.08, 0.55, 0.08, 0.16)
        add(bass, np.tanh(x * 1.6), (b + off) * BEAT, 0.42 * vel)

# --- pad: detuned saws, dark/bright crossfaded by a slow LFO ----------------------------
pad = bus()
for c in range(BARS // 2):
    notes = CHORDS[ROOTS[c]]
    n = int((2 * BAR + 1.5) * SR)
    stereo = np.zeros((2, n))
    for k, s in enumerate(notes):
        for v, det in enumerate((-0.12, -0.05, 0.0, 0.06, 0.13)):
            ch = v % 2
            stereo[ch] += saw(hz(s + det), n, phase=rng.random())
    e = env_adsr(n, 0.9, 0.5, 0.85, 1.2, 2 * BAR)
    stereo *= e
    dark, bright = lowpass(stereo, 700, 4), lowpass(stereo, 2400, 4)
    tt = (np.arange(n) / SR + c * 2 * BAR)
    lfo = 0.5 - 0.5 * np.cos(2 * np.pi * tt / (8 * BAR))  # opens up over 8 bars
    add(pad, dark * (1 - lfo) + bright * lfo, c * 2 * BAR, 0.075)

# --- slowed formant lead (bars 9-16): sounds like a pitched-down vocal chop ------------
# (bar, beat, semitones from A1, length in beats)
MELODY = [
    (8, 0, 43, 1.5), (8, 1.5, 41, 0.5), (8, 2, 39, 2),
    (9, 0, 38, 1), (9, 1, 36, 1), (9, 2, 39, 2),
    (10, 0, 43, 1.5), (10, 1.5, 46, 0.5), (10, 2, 43, 1), (10, 3, 41, 1),
    (11, 0, 39, 3),
    (12, 0, 43, 1.5), (12, 1.5, 41, 0.5), (12, 2, 39, 2),
    (13, 0, 38, 1), (13, 1, 36, 1), (13, 2, 34, 2),
    (14, 0, 36, 1), (14, 1, 38, 1), (14, 2, 39, 2),
    (15, 0, 36, 2),
]
lead = bus()
prev = None
for bar, beat, semi, length in MELODY:
    n = int((length * BEAT + 0.6) * SR)
    tt = np.arange(n) / SR
    f = np.full(n, hz(semi))
    if prev is not None:                         # glide from the previous note
        f *= 2 ** ((prev - semi) / 12 * np.exp(-tt * 18))
    f *= 1 + 0.006 * np.sin(2 * np.pi * 5.2 * tt) * np.clip(tt / 0.3, 0, 1)  # late vibrato
    src = saw(f, n)
    # Two vowel formants ("ah") -> vocal-ish timbre
    x = bandpass(src, 650, 1000) * 1.0 + bandpass(src, 1050, 1350) * 0.6 + lowpass(src, 400) * 0.4
    x *= env_adsr(n, 0.03, 0.2, 0.75, 0.35, length * BEAT)
    add(lead, x, (bar * 4 + beat) * BEAT, 0.5)
    prev = semi

# --- rain bed ---------------------------------------------------------------------------
rain = np.vstack([bandpass(rng.standard_normal(L), 400, 6000) for _ in range(2)])
rain *= 0.022 * (1 + 0.25 * np.sin(2 * np.pi * t_all / (4 * BAR)))

# --- mix ----------------------------------------------------------------------------------
lead_fx = lead + circ_delay(lead, 0.75 * BEAT, 0.38) * 0.45
music = pad * duck + bass * duck + lead_fx * (0.6 + 0.4 * duck)
wet = circ_reverb(music + claps * 0.8 + hats * 0.3, 4.5, 1.1, 5000, 1)
mix = drums + claps + hats + music + wet * 0.4 + rain * (0.7 + 0.3 * duck)

# Filter two copies back to back and keep the second, so the filter state wraps too.
mix = highpass(np.concatenate([mix, mix], axis=1), 28)[:, L:]
rms = lambda x: float(np.sqrt(np.mean(x ** 2)))
print("layer rms:", {k: round(rms(v), 4) for k, v in dict(
    kick=drums, clap=claps, hats=hats, bass=bass * duck, pad=pad * duck, lead=lead_fx, reverb=wet * 0.4, rain=rain).items()})
mix /= np.max(np.abs(mix))                            # gentle glue: peaks just touch the soft clip
mix = np.tanh(mix * 1.2) / np.tanh(1.2)
mix /= np.max(np.abs(mix)) / 0.89                     # about -1 dBFS peak

# Seamless check: no click at the loop point.
seam = np.abs(mix[:, 0] - mix[:, -1]).max()
wavfile.write(OUT, SR, (mix.T * 32767).astype(np.int16))
print(f"wrote {OUT}: {L / SR:.1f}s, seam jump {seam:.4f}")
