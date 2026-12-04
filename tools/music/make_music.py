#!/usr/bin/env python3
"""
배경 음악 만들기 (런처 + 게임 4개).

악보를 코드로 짜서 소리를 합성하고, 끊김 없이 반복되는 ogg 파일로 저장합니다.
외부 음원·샘플을 쓰지 않으므로 저작권 걱정이 없습니다.

    python3 tools/music/make_music.py           # Assets/FishPond/Resources/FishPond/Music/*.ogg 로 저장
    python3 tools/music/make_music.py --wav     # wav도 함께 남김 (확인용)

다른 음악으로 바꾸려면 같은 이름(FishPond.ogg 등)으로 파일만 바꿔 넣으면 됩니다 (mp3/wav도 됨, 확장자만 다르면 기존 ogg는 지울 것).
"""
import os
import subprocess
import sys

import numpy as np

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "FishPond", "Resources", "FishPond", "Music")

NOTE = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6,
        "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11}


def hz(midi):
    return 440.0 * 2 ** ((midi - 69) / 12.0)


# ------------------------------------------------------------------ 악기
def env(n, a=0.005, d=0.3, s=0.0, r=0.05, dur=None):
    """간단한 ADSR. n = 샘플 수, dur = 건반을 누르고 있는 시간(초)"""
    t = np.arange(n) / SR
    e = np.ones(n)
    ai = max(1, int(a * SR))
    e[:ai] = np.linspace(0, 1, ai)
    dec = s + (1 - s) * np.exp(-(t - a) / max(d, 1e-3))
    e[ai:] = dec[ai:]
    if dur is not None:
        ri = int(dur * SR)
        if ri < n:
            tail = np.exp(-(t[ri:] - dur) / max(r, 1e-3))
            e[ri:] = e[ri] * tail if ri > 0 else tail
    return e


def marimba(f, dur, vel=1.0):
    n = int((dur + 0.9) * SR)
    t = np.arange(n) / SR
    w = np.sin(2 * np.pi * f * t) + 0.22 * np.sin(2 * np.pi * f * 3.93 * t) * np.exp(-t / 0.05)
    w += 0.08 * np.sin(2 * np.pi * f * 9.2 * t) * np.exp(-t / 0.015)
    return w * env(n, a=0.002, d=0.38) * vel


def glock(f, dur, vel=1.0):
    n = int((dur + 1.4) * SR)
    t = np.arange(n) / SR
    w = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t / 0.25)
    w += 0.15 * np.sin(2 * np.pi * f * 5.4 * t) * np.exp(-t / 0.08)
    return w * env(n, a=0.001, d=0.7) * vel


def pluck(f, dur, vel=1.0, bright=0.5):
    """우쿨렐레 느낌의 줄 튕김 (Karplus-Strong)"""
    n = int((dur + 0.8) * SR)
    p = max(2, int(SR / f))
    rng = np.random.default_rng(int(f * 100) % 9973)
    buf = rng.uniform(-1, 1, p)
    out = np.empty(n)
    k = 0.5 + 0.49 * bright
    for i in range(n):
        out[i] = buf[i % p]
        buf[i % p] = k * buf[i % p] + (1 - k) * buf[(i + 1) % p]
        buf[i % p] *= 0.996
    return out * env(n, a=0.001, d=0.6) * vel


def square(f, dur, vel=1.0, harm=7, vib=0.0):
    n = int((dur + 0.25) * SR)
    t = np.arange(n) / SR
    ph = 2 * np.pi * f * t
    if vib:
        ph += vib * np.sin(2 * np.pi * 5.5 * t) * np.clip((t - 0.15) * 4, 0, 1)
    w = sum(np.sin(k * ph) / k for k in range(1, harm * 2, 2))
    return w * 0.6 * env(n, a=0.01, d=0.25, s=0.55, r=0.06, dur=dur) * vel


def flute(f, dur, vel=1.0):
    n = int((dur + 0.3) * SR)
    t = np.arange(n) / SR
    ph = 2 * np.pi * f * t + 0.012 * f / 5.0 * np.sin(2 * np.pi * 5.2 * t) * np.clip((t - 0.2) * 3, 0, 1)
    w = np.sin(ph) + 0.18 * np.sin(2 * ph) + 0.06 * np.sin(3 * ph)
    rng = np.random.default_rng(int(f) % 977)
    w += 0.03 * rng.standard_normal(n) * np.exp(-t / 0.08)
    return w * env(n, a=0.04, d=0.4, s=0.7, r=0.1, dur=dur) * vel


def bass(f, dur, vel=1.0):
    n = int((dur + 0.2) * SR)
    t = np.arange(n) / SR
    ph = 2 * np.pi * f * t
    w = np.sin(ph) + 0.3 * np.sin(2 * ph) + 0.12 * np.sin(3 * ph)
    return w * env(n, a=0.004, d=0.35, s=0.45, r=0.05, dur=dur) * vel


def pad(freqs, dur, vel=1.0):
    n = int((dur + 0.6) * SR)
    t = np.arange(n) / SR
    w = np.zeros(n)
    for f in freqs:
        for det in (-0.004, 0.004):
            ph = 2 * np.pi * f * (1 + det) * t
            w += np.sin(ph) + 0.25 * np.sin(2 * ph)
    w /= max(1, len(freqs) * 2)
    return w * env(n, a=0.35, d=1.0, s=0.8, r=0.4, dur=dur) * vel


def kick(vel=1.0):
    n = int(0.3 * SR)
    t = np.arange(n) / SR
    f = 50 + 90 * np.exp(-t / 0.04)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) * np.exp(-t / 0.12) * vel


def noise_hit(dur, decay, hp=True, seed=1):
    n = int(dur * SR)
    t = np.arange(n) / SR
    w = np.random.default_rng(seed).standard_normal(n)
    if hp:
        w = np.diff(np.concatenate([[0], w]))
    return w * np.exp(-t / decay)


def snare(vel=1.0):
    n = int(0.2 * SR)
    t = np.arange(n) / SR
    tone = np.sin(2 * np.pi * 190 * t) * np.exp(-t / 0.05)
    return (0.5 * tone + 0.5 * noise_hit(0.2, 0.06, seed=3)) * vel


def clap(vel=1.0):
    w = np.zeros(int(0.25 * SR))
    for k, off in enumerate((0, 0.012, 0.024)):
        h = noise_hit(0.2, 0.03 if k < 2 else 0.08, seed=5 + k)
        i = int(off * SR)
        w[i:i + len(h)] += h[:len(w) - i]
    return w * 0.45 * vel


def hat(vel=1.0):
    return noise_hit(0.06, 0.012, seed=7) * 0.35 * vel


def shaker(vel=1.0):
    n = int(0.09 * SR)
    t = np.arange(n) / SR
    e = np.minimum(t / 0.02, 1) * np.exp(-t / 0.03)
    return np.diff(np.concatenate([[0], np.random.default_rng(11).standard_normal(n)])) * e * 0.3 * vel


def tom(f, vel=1.0):
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    ff = f * (1 + 0.6 * np.exp(-t / 0.03))
    return np.sin(2 * np.pi * np.cumsum(ff) / SR) * np.exp(-t / 0.15) * vel


# ------------------------------------------------------------------ 곡 짜기
class Track:
    def __init__(self, bpm, bars, beats=4, swing=0.0):
        self.bpm, self.bars, self.beats, self.swing = bpm, bars, beats, swing
        self.beat = 60.0 / bpm
        self.length = bars * beats * self.beat
        self.buf = np.zeros(int((self.length + 3.0) * SR))

    def t(self, bar, beat):
        """bar 번째 마디, beat 박(소수 가능) → 초. 8분음표 뒷박에 스윙 적용"""
        b = beat
        frac = b - np.floor(b)
        if self.swing and abs(frac - 0.5) < 1e-6:
            b = np.floor(b) + 0.5 + self.swing * 0.5
        return (bar * self.beats + b) * self.beat

    def add(self, sec, wave, gain=1.0, pan=0.0):
        i = int(sec * SR)
        j = min(len(self.buf), i + len(wave))
        self.buf[i:j] += wave[:j - i] * gain

    def render(self):
        n = int(self.length * SR)
        out = self.buf[:n].copy()
        tail = self.buf[n:]
        out[:len(tail)] += tail  # 끝에서 넘친 소리를 처음에 겹쳐 이음매 없이 반복
        out = np.tanh(out * 1.1)
        peak = np.max(np.abs(out)) + 1e-9
        return out / peak * 0.75


def chord_notes(name, octave=4):
    """'C', 'Am', 'G7', 'Bb', 'F#m' → MIDI 번호 목록"""
    minor = name.endswith("m") and not name.endswith("maj")
    seventh = "7" in name
    root = name.rstrip("m7")
    r = 12 * (octave + 1) + NOTE[root]
    notes = [r, r + (3 if minor else 4), r + 7]
    if seventh:
        notes.append(r + 10)
    return notes


def scale_notes(key, minor=False, lo=60, hi=86):
    steps = [0, 2, 3, 5, 7, 8, 10] if minor else [0, 2, 4, 5, 7, 9, 11]
    k = NOTE[key]
    return [m for m in range(lo, hi + 1) if (m - k) % 12 in steps]


def make_melody(rng, chords, key, minor, rhythms, lo=67, hi=86):
    """마디마다 리듬 하나, 강박엔 코드음, 나머지는 음계 따라 한두 칸씩. 2마디 동기 반복으로 노래처럼."""
    sc = scale_notes(key, minor, lo, hi)
    notes = []  # (bar, beat, dur, midi)
    prev = sc[len(sc) // 2]
    motif = None
    for bar, ch in enumerate(chords):
        tones = [m for m in sc if (m % 12) in {c % 12 for c in chord_notes(ch)}]
        phrase_pos = bar % 4
        if phrase_pos in (0, 2) and motif is not None and rng.random() < 0.6:
            # 동기 반복 (코드에 맞게 옮김)
            shift_to = min(tones, key=lambda m: abs(m - motif[0][2] - 0))
            delta = shift_to - motif[0][2]
            for (b, d, m) in motif:
                mm = m + delta
                if mm not in sc:
                    mm = min(sc, key=lambda x: abs(x - mm))
                notes.append((bar, b, d, mm))
            prev = notes[-1][3]
            continue
        rh = rhythms[rng.integers(len(rhythms))]
        if bar % 8 == 7:  # 프레이즈 끝: 길게 쉬어 감
            rh = [(0, 1.5), (1.5, 0.5), (2, 2)]
        cur = []
        for k, (b, d) in enumerate(rh):
            strong = abs(b - round(b)) < 1e-6 and int(round(b)) % 2 == 0
            if strong or k == len(rh) - 1:
                cand = sorted(tones, key=lambda m: abs(m - prev))[:3]
                m = cand[rng.integers(len(cand))]
            else:
                i = sc.index(min(sc, key=lambda x: abs(x - prev)))
                i = int(np.clip(i + rng.choice([-2, -1, -1, 1, 1, 2]), 0, len(sc) - 1))
                m = sc[i]
            if bar % 8 == 7 and k == len(rh) - 1:
                m = min([x for x in sc if x % 12 == NOTE[key]], key=lambda x: abs(x - prev))
            cur.append((b, d, m))
            prev = m
        if phrase_pos in (0, 2):
            motif = cur
        for (b, d, m) in cur:
            notes.append((bar, b, d, m))
    return notes


BOUNCY = [
    [(0, 0.5), (0.5, 0.5), (1, 1), (2, 0.5), (2.5, 0.5), (3, 1)],
    [(0, 1), (1, 0.5), (1.5, 0.5), (2, 1.5), (3.5, 0.5)],
    [(0, 0.5), (0.5, 0.5), (1, 0.5), (1.5, 0.5), (2, 1), (3, 1)],
    [(0, 1.5), (1.5, 0.5), (2, 0.5), (2.5, 0.5), (3, 1)],
    [(0, 0.75), (0.75, 0.25), (1, 1), (2, 0.75), (2.75, 0.25), (3, 1)],
]
GENTLE = [
    [(0, 2), (2, 1), (3, 1)],
    [(0, 1), (1, 1), (2, 2)],
    [(0, 1.5), (1.5, 0.5), (2, 2)],
    [(0, 1), (1, 0.5), (1.5, 0.5), (2, 2)],
]


def song(name, bpm, key, minor, prog_a, prog_b, lead, seed, style):
    rng = np.random.default_rng(seed)
    chords = prog_a + prog_b + prog_a
    tr = Track(bpm, len(chords), swing=style.get("swing", 0.0))
    rh = GENTLE if style.get("gentle") else BOUNCY
    mel = make_melody(rng, chords, key, minor, rh, *style.get("range", (67, 86)))
    # B 부분에서는 멜로디를 살짝 다르게 (새로 짬)
    mel_b = make_melody(np.random.default_rng(seed + 1), prog_b, key, minor, rh, *style.get("range", (67, 86)))
    nb = len(prog_a)
    mel = [x for x in mel if not (nb <= x[0] < nb + len(prog_b))] + [(b + nb, bb, d, m) for (b, bb, d, m) in mel_b]

    lead_gain = style.get("lead_gain", 0.32)
    for bar, beat, dur, m in mel:
        tr.add(tr.t(bar, beat), lead(hz(m), dur * tr.beat * 0.95), lead_gain)

    for bar, ch in enumerate(chords):
        cn = chord_notes(ch, 3)
        root = cn[0] - 12
        # 베이스
        if style.get("bass") == "walk":
            seq = [root, root + 7, root + 12, root + 7]
            for k, m in enumerate(seq):
                tr.add(tr.t(bar, k), bass(hz(m), tr.beat * 0.6), 0.42)
        elif style.get("bass") == "pulse":
            for k in range(8):
                m = root if k % 4 != 3 else root + 7
                tr.add(tr.t(bar, k * 0.5), bass(hz(m), tr.beat * 0.3), 0.36)
        else:
            tr.add(tr.t(bar, 0), bass(hz(root), tr.beat * 1.6), 0.45)
            tr.add(tr.t(bar, 2), bass(hz(root + 7), tr.beat * 1.6), 0.38)

        # 반주
        comp = style.get("comp", "uke")
        if comp == "uke":
            for beat in (0.5, 1.5, 2.5, 3.5) if not style.get("onbeat") else (0, 1, 2, 3):
                for k, m in enumerate(cn):
                    tr.add(tr.t(bar, beat) + k * 0.012, pluck(hz(m + 12), tr.beat * 0.4, bright=0.6), 0.16)
        elif comp == "marimba_arp":
            seq = [cn[0], cn[1], cn[2], cn[1] + 12 if False else cn[1]]
            pat = [cn[0], cn[2], cn[1] + 12, cn[2], cn[0] + 12, cn[2], cn[1] + 12, cn[2]]
            for k, m in enumerate(pat):
                tr.add(tr.t(bar, k * 0.5), marimba(hz(m), tr.beat * 0.4), 0.15)
        elif comp == "pad":
            tr.add(tr.t(bar, 0), pad([hz(m + 12) for m in cn], tr.beat * 4), 0.22)
        elif comp == "stab":
            for beat in (0.5, 1.5, 2.5, 3.5):
                for m in cn:
                    tr.add(tr.t(bar, beat), square(hz(m + 12), tr.beat * 0.18, harm=4), 0.07)

        if style.get("sparkle") and bar >= nb and bar < nb + len(prog_b):
            for k, m in enumerate([cn[0] + 24, cn[1] + 24, cn[2] + 24, cn[1] + 24]):
                tr.add(tr.t(bar, k + 0.75), glock(hz(m), 0.2), 0.08)

        # 북
        dr = style.get("drums", "pop")
        if dr == "none":
            continue
        if dr == "soft":
            tr.add(tr.t(bar, 0), kick(0.6), 0.35)
            for k in range(8):
                tr.add(tr.t(bar, k * 0.5), shaker(0.8 if k % 2 else 0.5), 0.5)
            continue
        for k in (0, 2) if dr != "four" else (0, 1, 2, 3):
            tr.add(tr.t(bar, k), kick(), 0.55)
        if dr == "pop" and bar % 2 == 1:
            tr.add(tr.t(bar, 2.5), kick(0.7), 0.4)
        for k in (1, 3):
            tr.add(tr.t(bar, k), clap() if style.get("clap") else snare(), 0.35)
        for k in range(8):
            tr.add(tr.t(bar, k * 0.5), hat(1.0 if k % 2 else 0.6), 0.5)
        if dr == "adventure" and bar % 4 == 3:
            for k, f in enumerate((220, 180, 150, 120)):
                tr.add(tr.t(bar, 3 + k * 0.25), tom(f), 0.35)

    return tr.render()


SONGS = {
    # 런처: 차분하고 밝게
    "Launcher": dict(bpm=92, key="F", minor=False,
                     prog_a=["F", "C", "Dm", "Bb", "F", "C", "Bb", "C"],
                     prog_b=["Bb", "C", "Am", "Dm", "Bb", "C", "F", "F"],
                     lead=marimba, seed=11,
                     style=dict(gentle=True, comp="pad", drums="soft", sparkle=True, lead_gain=0.34)),
    # 뜰채 바다: 통통 튀는 마림바 + 우쿨렐레
    "FishPond": dict(bpm=120, key="C", minor=False,
                     prog_a=["C", "G", "Am", "F", "C", "G", "F", "G"],
                     prog_b=["F", "G", "Em", "Am", "F", "G", "C", "C"],
                     lead=marimba, seed=23,
                     style=dict(comp="uke", drums="pop", sparkle=True, lead_gain=0.36)),
    # 상어 구조대: 모험 느낌 (단조지만 경쾌하게)
    "SharkRescue": dict(bpm=138, key="D", minor=True,
                        prog_a=["Dm", "Bb", "C", "Dm", "Dm", "Bb", "C", "A7"],
                        prog_b=["Bb", "C", "Am", "Dm", "Bb", "C", "A7", "A7"],
                        lead=lambda f, d: square(f, d, harm=5), seed=37,
                        style=dict(comp="stab", bass="pulse", drums="adventure", lead_gain=0.24, range=(62, 81))),
    # 바다 청소대: 신나는 박수 리듬 + 글로켄슈필
    "OceanCleanup": dict(bpm=126, key="G", minor=False,
                         prog_a=["G", "Em", "C", "D", "G", "Em", "C", "D"],
                         prog_b=["C", "D", "Bm", "Em", "C", "D", "G", "G"],
                         lead=glock, seed=51,
                         style=dict(comp="marimba_arp", bass="walk", drums="pop", clap=True, lead_gain=0.3)),
    # 거북이 알 지키기: 따뜻한 플루트 + 스윙
    "TurtleNest": dict(bpm=104, key="F", minor=False,
                       prog_a=["F", "Dm", "Bb", "C", "F", "Dm", "Bb", "C"],
                       prog_b=["Bb", "C", "Am", "Dm", "Gm", "C", "F", "F"],
                       lead=flute, seed=67,
                       style=dict(comp="uke", onbeat=False, drums="soft", swing=0.33, gentle=True, lead_gain=0.3, range=(65, 84))),
}


def write(name, audio, keep_wav):
    os.makedirs(OUT, exist_ok=True)
    wav = os.path.join(OUT, name + ".wav") if keep_wav else os.path.join("/tmp", name + ".wav")
    pcm = (np.clip(audio, -1, 1) * 32767).astype("<i2")
    import wave
    with wave.open(wav, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    ogg = os.path.join(OUT, name + ".ogg")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", "4", ogg], check=True)
    print("%-13s %5.1f초  %s" % (name, len(audio) / SR, os.path.relpath(ogg, ROOT)))


if __name__ == "__main__":
    keep = "--wav" in sys.argv
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    for name, spec in SONGS.items():
        if only and name not in only:
            continue
        write(name, song(name, **spec), keep)
