"""Tiny pure-Python synthesiser (no numpy) that generates every sound effect and the music loops.
Everything is float lists in [-1, 1] at SR Hz, mono, converted to 16-bit PCM at the end."""
from __future__ import annotations

import math
import random
from array import array

SR = 22050
TAU = math.tau


# ---------------------------------------------------------------- primitives
def env(n: int, a=0.005, d=0.05, s=0.6, r=0.05) -> list[float]:
    """ADSR as a list (times in seconds); sustain fills the middle."""
    a, d, r = int(a * SR), int(d * SR), int(r * SR)
    out = []
    for i in range(n):
        if i < a: v = i / max(1, a)
        elif i < a + d: v = 1 - (1 - s) * (i - a) / max(1, d)
        elif i < n - r: v = s
        else: v = s * max(0.0, (n - i) / max(1, r))
        out.append(v)
    return out


def tone(freq: float, dur: float, kind="sine", vol=0.5, a=0.005, d=0.05, s=0.6, r=0.05, sweep=None, vib=0.0) -> list[float]:
    n = int(dur * SR)
    e = env(n, a, d, s, r)
    out, ph = [], 0.0
    for i in range(n):
        f = freq if sweep is None else freq + (sweep - freq) * (i / n)
        if vib: f *= 1 + vib * math.sin(TAU * 5.5 * i / SR)
        ph += TAU * f / SR
        if kind == "sine": w = math.sin(ph)
        elif kind == "square": w = 1.0 if math.sin(ph) >= 0 else -1.0
        elif kind == "saw": w = 2 * ((ph / TAU) % 1.0) - 1
        elif kind == "tri": w = 2 * abs(2 * ((ph / TAU) % 1.0) - 1) - 1
        else: w = math.sin(ph)
        out.append(w * e[i] * vol)
    return out


def noise(dur: float, vol=0.5, a=0.001, d=0.05, s=0.0, r=0.02, hp=False, seed=1) -> list[float]:
    n = int(dur * SR); e = env(n, a, d, s, r); rng = random.Random(seed)
    out, prev = [], 0.0
    for i in range(n):
        x = rng.uniform(-1, 1)
        v = (x - prev) * 0.5 if hp else x       # crude high-pass = brighter noise
        prev = x
        out.append(v * e[i] * vol)
    return out


def mix_into(dst: list[float], src: list[float], at: int = 0, gain: float = 1.0):
    """Add src into dst starting at sample `at`; wraps around the end (for seamless loops)."""
    n = len(dst)
    for i, v in enumerate(src):
        dst[(at + i) % n] += v * gain


def concat(*parts: list[float]) -> list[float]:
    out: list[float] = []
    for p in parts: out += p
    return out


def pcm16(samples: list[float], peak=0.92) -> bytes:
    m = max((abs(x) for x in samples), default=0) or 1.0
    k = min(1.0, peak / m) if m > peak else 1.0       # only attenuate, never boost quiet sfx
    arr = array("h", (int(max(-1, min(1, x * k)) * 32767) for x in samples))
    return arr.tobytes()


def hz(note: str) -> float:
    names = {"C": 0, "C#": 1, "D": 2, "D#": 3, "E": 4, "F": 5, "F#": 6, "G": 7, "G#": 8, "A": 9, "A#": 10, "B": 11}
    name, octave = note[:-1], int(note[-1])
    return 440.0 * 2 ** ((names[name] + 12 * (octave + 1) - 69) / 12)


# ---------------------------------------------------------------- drums
def kick(): return tone(130, 0.22, "sine", 0.9, a=0.001, d=0.12, s=0.0, r=0.06, sweep=42)
def snare(): return [x + y for x, y in zip(noise(0.16, 0.45, d=0.1, r=0.04), tone(190, 0.16, "tri", 0.35, a=0.001, d=0.08, s=0, r=0.03) )]
def hat(open_=False): return noise(0.18 if open_ else 0.05, 0.22, a=0.0005, d=0.04 if not open_ else 0.14, r=0.02, hp=True, seed=3)
def shaker(): return noise(0.06, 0.12, a=0.004, d=0.04, r=0.02, hp=True, seed=5)
def clave(): return tone(2400, 0.06, "sine", 0.35, a=0.0005, d=0.03, s=0, r=0.02)
def conga(hi=True): return tone(380 if hi else 270, 0.14, "sine", 0.5, a=0.001, d=0.08, s=0, r=0.03, sweep=300 if hi else 210)


# ---------------------------------------------------------------- sound effects
def _sfx() -> dict[str, list[float]]:
    S = {}
    S["click"] = concat(tone(900, 0.03, "square", 0.18, a=0.0005, d=0.02, s=0, r=0.01), tone(1300, 0.03, "square", 0.14, a=0.0005, d=0.02, s=0, r=0.01))
    S["error"] = concat(tone(200, 0.09, "square", 0.25, s=0.8, r=0.02), tone(150, 0.14, "square", 0.25, s=0.8, r=0.05))
    S["deploy"] = [a + b for a, b in zip(tone(220, 0.28, "tri", 0.45, sweep=520, a=0.01, d=0.1, s=0.5, r=0.1),
                                          noise(0.28, 0.12, a=0.05, d=0.2, r=0.04, hp=True, seed=7))]
    S["hit"] = [a + b for a, b in zip(noise(0.12, 0.5, d=0.07, r=0.03), tone(140, 0.12, "sine", 0.55, sweep=60, a=0.001, d=0.06, s=0, r=0.03))]
    S["hit_big"] = [a + b + c for a, b, c in zip(noise(0.3, 0.6, d=0.18, r=0.08), tone(110, 0.3, "sine", 0.8, sweep=40, a=0.001, d=0.2, s=0, r=0.08),
                                                  tone(70, 0.3, "saw", 0.25, sweep=35, a=0.001, d=0.15, s=0, r=0.08))]
    S["heal"] = concat(*[tone(f, 0.09, "sine", 0.3, a=0.005, d=0.05, s=0.4, r=0.05) for f in (523, 659, 784, 1047)])
    S["shield"] = [a + b for a, b in zip(tone(700, 0.25, "tri", 0.28, sweep=1100, a=0.01, d=0.1, s=0.4, r=0.1), tone(1400, 0.25, "sine", 0.12, a=0.02, d=0.1, s=0.3, r=0.1))]
    S["stun"] = [a + b for a, b in zip(tone(880, 0.3, "square", 0.18, sweep=220, s=0.6, r=0.08, vib=0.03), tone(440, 0.3, "sine", 0.2, sweep=110, s=0.6, r=0.08))]
    S["ko"] = concat([a + b for a, b in zip(noise(0.35, 0.45, d=0.25, r=0.08), tone(200, 0.35, "saw", 0.4, sweep=45, a=0.001, d=0.2, s=0, r=0.1))],
                     tone(90, 0.25, "sine", 0.5, sweep=40, a=0.001, d=0.15, s=0, r=0.08))
    S["turn"] = concat(tone(660, 0.1, "sine", 0.35, s=0.5, r=0.05), tone(880, 0.16, "sine", 0.35, s=0.5, r=0.08))
    S["coin"] = concat(tone(988, 0.07, "square", 0.2, s=0.6, r=0.02), tone(1319, 0.22, "square", 0.2, a=0.002, d=0.1, s=0.4, r=0.1))
    S["pack_shake"] = [x * 1.0 for x in concat(*[tone(90 + (i % 2) * 20, 0.07, "saw", 0.3, a=0.002, d=0.04, s=0.3, r=0.02) for i in range(8)])]
    S["pack_burst"] = [a + b + c for a, b, c in zip(noise(0.6, 0.55, d=0.4, r=0.15), tone(300, 0.6, "saw", 0.25, sweep=1800, a=0.01, d=0.4, s=0.2, r=0.15),
                                                      tone(80, 0.6, "sine", 0.6, sweep=40, a=0.001, d=0.3, s=0, r=0.2))]
    S["flip"] = [a + b for a, b in zip(noise(0.08, 0.25, d=0.05, r=0.02, hp=True, seed=9), tone(500, 0.08, "tri", 0.2, sweep=900, a=0.001, d=0.04, s=0, r=0.03))]
    S["flip_rare"] = concat(S["flip"], tone(784, 0.18, "sine", 0.3, s=0.5, r=0.1))
    S["flip_epic"] = concat(S["flip"], *[tone(f, 0.1, "square", 0.2, s=0.5, r=0.05) for f in (523, 659, 784)], tone(1047, 0.3, "square", 0.22, s=0.4, r=0.15))
    S["flip_legend"] = concat(S["flip"], *[tone(f, 0.09, "tri", 0.3, s=0.6, r=0.04) for f in (392, 523, 659, 784, 1047)],
                              [a + b + c for a, b, c in zip(tone(1047, 0.7, "tri", 0.3, s=0.6, r=0.3, vib=0.01), tone(1319, 0.7, "sine", 0.22, s=0.6, r=0.3), tone(1568, 0.7, "sine", 0.18, s=0.6, r=0.3))])
    chord = lambda fs, dur, kind="tri", vol=0.22: [sum(v) for v in zip(*[tone(f, dur, kind, vol, s=0.7, r=0.12) for f in fs])]
    S["victory"] = concat(chord([523, 659, 784], 0.16), chord([587, 740, 880], 0.16), chord([659, 784, 988], 0.16), chord([784, 988, 1175, 1568], 0.7))
    S["defeat"] = concat(chord([392, 466, 587], 0.25, "saw", 0.12), chord([349, 415, 523], 0.25, "saw", 0.12), chord([294, 349, 440], 0.8, "saw", 0.12))
    return S


def build_sfx() -> dict[str, bytes]:
    return {k: pcm16(v) for k, v in _sfx().items()}


# ---------------------------------------------------------------- music
def _track(bpm: float, bars: int, energetic: bool, seed: int) -> list[float]:
    """Afrobeat-flavoured loop: 3-2 clave feel, syncopated kick, off-beat hats, minor-pentatonic bass + lead."""
    rng = random.Random(seed)
    step = 60.0 / bpm / 4                         # 16th note (s)
    S = int(step * SR)
    total = S * 16 * bars
    buf = [0.0] * total
    prog = [("A", 1, ["A3", "C4", "E4"]), ("F", 1, ["F3", "A3", "C4"]), ("G", 1, ["G3", "B3", "D4"]), ("E", 1, ["E3", "G3", "B3"])]
    bass_root = {"A": "A1", "F": "F1", "G": "G1", "E": "E1"}
    scale = ["A4", "C5", "D5", "E5", "G5", "A5"]
    kicks = {0, 3, 8, 10} if energetic else {0, 10}
    snares = {4, 12}
    clave_hits = {0, 3, 6, 10, 12}
    for bar in range(bars):
        root, _, chord = prog[bar % 4]
        base = bar * 16
        for st in range(16):
            at = (base + st) * S
            if st in kicks: mix_into(buf, kick(), at, 0.9 if energetic else 0.7)
            if st in snares and energetic: mix_into(buf, snare(), at, 0.6)
            if st in clave_hits: mix_into(buf, clave(), at, 0.35 if energetic else 0.22)
            if st % 2 == 1: mix_into(buf, hat(st == 15), at, 0.5 if energetic else 0.35)
            elif energetic: mix_into(buf, shaker(), at, 0.5)
            if st in (2, 7, 11, 14): mix_into(buf, conga(st % 2 == 0), at, 0.4)
            # bass: syncopated
            if st in (0, 3, 6, 10, 13) :
                note = bass_root[root] if st != 6 else bass_root[root][0] + "2"
                mix_into(buf, tone(hz(note), step * 2.4, "saw" if energetic else "tri", 0.34, a=0.005, d=0.08, s=0.5, r=0.06), at, 0.9)
        # pad chord, once per bar
        for n in chord:
            mix_into(buf, tone(hz(n), step * 16, "sine", 0.1, a=0.15, d=0.3, s=0.7, r=0.3), base * S, 1.0)
        # lead: 2 short phrases
        pos = rng.choice([[0, 3, 6], [2, 6, 10], [0, 4, 7]]) if energetic else [4, 10]
        for p in pos:
            n = rng.choice(scale)
            dur = step * rng.choice([2, 3, 4])
            mix_into(buf, tone(hz(n), dur, "square" if energetic else "tri", 0.16 if energetic else 0.13, a=0.01, d=0.08, s=0.5, r=0.08, vib=0.008), (base + p) * S, 1.0)
        if energetic:   # 16th arpeggio texture on the chord
            for st in range(0, 16, 2):
                n = chord[(st // 2) % 3]
                mix_into(buf, tone(hz(n[:-1] + str(int(n[-1]) + 1)), step * 1.4, "sine", 0.07, a=0.003, d=0.05, s=0.2, r=0.04), (base + st) * S, 1.0)
    return buf


def build_music() -> dict[str, bytes]:
    return {"menu": pcm16(_track(94, 8, False, 11), 0.8), "battle": pcm16(_track(116, 8, True, 23), 0.85)}


def wav_bytes(pcm: bytes) -> bytes:
    import io, wave
    bio = io.BytesIO()
    with wave.open(bio, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm)
    return bio.getvalue()
