import difflib
import math
import os
import re
import subprocess
import sys
import tarfile
import wave
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = r"C:\VRChat\VRChat-2022.2.1\depot_438101"
SOUNDS = (".wav", ".ogg", ".mp3", ".flac", ".aif", ".aiff", ".m4a")
LEAST = 20
PLAIN = re.compile(r"^(assets|music|musics|sounds?|audios?|songs?|anims?|animations?|animation files|emotes?|dances?|"
                   r"compressed audio|sfx|files?|clips?)$", re.I)
INTRO = re.compile(r"(?<![a-z])(start|intro)(?![a-z])|(?<=[a-z])(Start|Intro)(?![a-z])", re.I)
SIDE = re.compile(r"(?<![a-z])(sfx|foley|crowd)(?![a-z])", re.I)
NOISE = re.compile(r"\(render\)|-?\s*emote\s*-\s*fortnite|\(player \d\)|\[?audiotrimmer\.com\]?|"
                   r"(?<![a-z])(mmd|emote|emotes|athena|music|loop|lp|mx|audio|song|wav|mp3|cmf|cmm|ip|dance|"
                   r"animation|anim|full|final|by)(?![a-z])", re.I)


def words(s):
    s = re.sub(r"(?<=[a-z])(?=[A-Z])", " ", s.replace("_", " "))
    s = INTRO.sub(" ", NOISE.sub(" ", s))
    return re.sub(r"[^\w]+", "", s.replace("_", "").lower())


def stem(path):
    return os.path.splitext(os.path.basename(path))[0]


def folder(path):
    return os.path.basename(os.path.dirname(path))


def intro(s):
    return bool(INTRO.search(s.replace("_", " ")))


def like(a, b):
    if not a or not b:
        return 0
    if a == b:
        return 1
    if min(len(a), len(b)) >= 4 and (a in b or b in a):
        return 0.9
    return difflib.SequenceMatcher(None, a, b).ratio()


def pair(clips, songs):
    got, no = {}, {}
    main = {c for c in clips if not intro(stem(c))}
    whole = [s for s in songs if not intro(stem(s)) and not SIDE.search(s.replace("_", " "))] or \
            [s for s in songs if not SIDE.search(s.replace("_", " "))]
    for c in clips:
        if c not in main and any(words(stem(m)) == words(stem(c)) for m in main):
            no[c] = "only the start of a dance that is there"
            continue
        name, best = words(stem(c)), (0, "")
        for s in whole:
            v = like(name, words(stem(s)))
            own = folder(s)
            if not PLAIN.match(own):
                v = max(v, like(name, words(own)))
                if folder(c) == own and sum(folder(x) == own for x in main) == 1:
                    v = max(v, 0.95)
            if v > best[0]:
                best = (v, s)
        if best[0] >= 0.75:
            got[c] = best[1]
    if not got and clips and len({words(stem(s)) for s in whole}) == 1:
        got[max(clips, key=clips.get)] = whole[0]
    for c in clips:
        if c not in got:
            no.setdefault(c, "no song for it")
    return got, no


def num(v):
    if isinstance(v, float):
        return ("Infinity" if v > 0 else "-Infinity") if math.isinf(v) else "0" if math.isnan(v) else "%.8g" % v
    return str(int(v)) if isinstance(v, bool) else str(v)


def text(data):
    if data[:5] == b"%YAML" or data[3:8] == b"%YAML":
        return data if len(set(re.findall(rb"\n    attribute: '?((?:Spine|Chest|UpperChest|Neck|Head|Left|Right) [^\r\n']+)",
                                          data))) >= LEAST else None
    import UnityPy
    clips = [o for o in UnityPy.load(data).objects if o.type.name == "AnimationClip"]
    if not clips:
        return None
    t = clips[0].read_typetree()
    curves = [c for c in t["m_FloatCurves"] if not c["path"]]
    if sum(bool(re.match(r"(Spine|Chest|UpperChest|Neck|Head|Left|Right) ", c["attribute"])) for c in curves) < LEAST:
        return None
    w = ["%YAML 1.1", "%TAG !u! tag:unity3d.com,2011:", "--- !u!74 &7400000", "AnimationClip:",
         "  serializedVersion: 6", "  m_FloatCurves:"]
    for c in curves:
        w += ["  - curve:", "      serializedVersion: 2", "      m_Curve:"]
        for k in c["curve"]["m_Curve"]:
            w += ["      - time: " + num(k["time"])] + [
                "        %s: %s" % (n, num(k.get(n, d))) for n, d in
                (("value", 0), ("inSlope", 0), ("outSlope", 0), ("weightedMode", 0), ("inWeight", 1 / 3),
                 ("outWeight", 1 / 3))]
        w += ["    attribute: " + c["attribute"], "    path: ", "    classID: 95"]
    w += ["  m_AnimationClipSettings:"]
    w += ["    %s: %s" % (k, num(v)) for k, v in t["m_AnimationClipSettings"].items()
          if isinstance(v, (int, float))]
    return ("\n".join(w) + "\n").encode()


def seconds(data):
    def of(n):
        m = re.search(rb"\n    " + n + rb": ([-\d.e]+)", data)
        return float(m.group(1)) if m else 0
    return max(0, of(b"m_StopTime") - of(b"m_StartTime"))


def read(package):
    names, found = {}, {}
    with tarfile.open(package, "r:*") as t:
        for m in t:
            p = m.name.replace("\\", "/").strip("./").split("/")
            if len(p) == 2 and m.isfile():
                if p[1] == "pathname":
                    names[p[0]] = t.extractfile(m).read().decode("utf-8", "replace").splitlines()[0].strip()
                elif p[1] == "asset":
                    n = names.get(p[0])
                    if n is None or n.lower().endswith(SOUNDS + (".anim",)):
                        found[p[0]] = t.extractfile(m).read()
    return {names[g]: d for g, d in found.items() if names.get(g, "").lower().endswith(SOUNDS + (".anim",))}


def clean(s):
    return re.sub(r'[<>:"/\\|?*\x00-\x1f]', "_", s).strip(" .")[:80] or "dance"


def key(name):
    return words(name) or name.lower()


def pack_name(package):
    s = re.sub(r"\s*\(\d+\)$", "", stem(package)).replace("39s-", "'s-")
    return clean(re.sub(r"^\d+-|-\d+$", "", s).replace("-", " ").strip().capitalize())


def song(data, kind, to):
    r = subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", "pipe:0", "-vn", "-ac", "1", "-ar", "48000", "-c:a",
                        "pcm_s16le", to], input=data, capture_output=True)
    if r.returncode or not os.path.exists(to):
        raise RuntimeError("its song can't be read: " + r.stderr.decode("utf-8", "replace").strip()[-120:])
    with wave.open(to) as w:
        return w.getnframes() / w.getframerate()


def pulse(path):
    import numpy as np
    with wave.open(path) as w:
        rate = w.getframerate()
        a = np.frombuffer(w.readframes(min(w.getnframes(), rate * 240)), np.int16).astype(np.float32)
    hop, size = rate // 100, 2048
    n = (len(a) - size) // hop
    if n < 200:
        return None
    win, edges = np.hanning(size).astype(np.float32), np.unique(np.geomspace(2, size // 3, 25).astype(int))
    was, out = None, np.zeros(n)
    for i in range(0, n, 2000):
        f = np.stack([a[k * hop:k * hop + size] * win for k in range(i, min(n, i + 2000))])
        m = np.log1p(np.add.reduceat(np.abs(np.fft.rfft(f)), edges, 1) / 1000)
        out[i:i + len(m)] = np.maximum(np.diff(m, axis=0, prepend=m[:1] if was is None else was), 0).sum(1)
        was = m[-1:]
    return np.maximum(out - np.convolve(out, np.ones(100) / 100, "same"), 0)


def repeats(path, clip):
    import numpy as np
    p = pulse(path)
    if p is None or not p.any():
        return 0
    n = 1 << (2 * len(p) - 1).bit_length()
    ac = np.fft.irfft(np.abs(np.fft.rfft(p, n)) ** 2)[:len(p)] / (len(p) - np.arange(len(p)))
    far = int(min(len(p) * 0.6 / 100 / (clip * 1.08), 24))
    if far < 1:
        return 0
    tries = np.arange(0.92, 1.08, 0.0005) * clip
    k = np.arange(1, far + 1) * 100
    v = np.array([np.interp(k * r, np.arange(len(p)), ac).mean() / ac[0] for r in tries])
    peaks = [i for i in range(1, len(v) - 1) if v[i] >= v[i - 1] and v[i] > v[i + 1] and v[i] >= 0.8 * v.max()]
    if not peaks or v.max() < 0.15 or v.max() < 3 * np.median(v):
        return 0
    return float(tries[min(peaks, key=lambda i: abs(tries[i] - clip))])


def beat(clip, tune, path):
    if clip < 0.5 or clip > 40:
        return 0
    n = round(tune / clip)
    if 1 <= n <= 4 and abs(tune / n - clip) < 0.015 * clip:
        return tune / n
    return repeats(path, clip)


def bring(package, to, there, only_list):
    files = read(package)
    songs = [p for p in files if p.lower().endswith(SOUNDS)]
    raw = [p for p in files if p.lower().endswith(".anim")]
    print("\n%s: %d clips, %d sounds" % (os.path.basename(package), len(raw), len(songs)))
    if not songs:
        print("  left out, there are no songs in it")
        return 0
    clips = {}
    for p in raw:
        try:
            t = text(files[p])
        except Exception as e:
            print("  - %s: can't be read (%s)" % (stem(p), e))
            continue
        if t:
            clips[p] = t
    got, no = pair({p: seconds(t) for p, t in clips.items()}, songs)
    for c, why in sorted(no.items()):
        print("  - %s: %s" % (stem(c), why))
    out, jobs, taken = os.path.join(to, pack_name(package)), [], set()
    for c, s in sorted(got.items()):
        name, long = clean(stem(c)), seconds(clips[c])
        if name.lower() in taken or any(0.6 * x <= long <= 1.6 * x for x in there.get(key(name), [])):
            print("  = %s: already there" % name)
            continue
        taken.add(name.lower())
        jobs.append((c, s, name, long))
    for _, _, name, long in jobs:
        there.setdefault(key(name), []).append(long)

    def put(job):
        c, s, name, long = job
        if only_list:
            return "  + %s  <-  %s" % (name, os.path.basename(s))
        os.makedirs(out, exist_ok=True)
        base = os.path.join(out, name)
        if any(os.path.exists(base + e) for e in (".anim", ".wav")):
            return "  = %s: already there" % name
        try:
            tune = song(files[s], s, base + ".wav")
        except Exception as e:
            return "  - %s: %s" % (name, e)
        r = beat(long, tune, base + ".wav")
        if r:
            with open(base + ".beat.txt", "w", newline="") as f:
                f.write("round %.5f\r\nlater 0\r\n" % r)
        with open(base + ".anim", "wb") as f:
            f.write(clips[c])
        return "  + %s  <-  %s  (%.1f s, song %.1f s%s)" % (name, os.path.basename(s), long, tune, ", on the beat" if r else "")

    with ThreadPoolExecutor(4) as ex:
        said = list(ex.map(put, jobs))
    print("\n".join(said) if said else "  nothing new")
    return sum(x.startswith("  +") for x in said)


def main():
    a = sys.argv[1:]
    only_list = "--list" in a
    a = [x for x in a if x != "--list"]
    to = os.path.join(GAME, "UserData", "MonoVRC", "Animations")
    if "--to" in a:
        i = a.index("--to")
        to = a[i + 1]
        del a[i:i + 2]
    if not a:
        a = [os.path.join(HERE, "packages")]
        os.makedirs(a[0], exist_ok=True)
    packages = []
    for x in a:
        packages += [x] if os.path.isfile(x) else sorted(
            os.path.join(x, f) for f in os.listdir(x) if f.lower().endswith(".unitypackage"))
    there = {}
    for root, _, fs in os.walk(to):
        for f in fs:
            if f.lower().endswith(".anim"):
                with open(os.path.join(root, f), "rb") as h:
                    there.setdefault(key(stem(f)), []).append(seconds(h.read()))
    n = 0
    for p in packages:
        try:
            n += bring(p, to, there, only_list)
        except Exception as e:
            print("\n%s: can't be read: %s" % (os.path.basename(p), e))
    print("\n%d packages, %d dances with their songs %s" % (len(packages), n, "found" if only_list else "added"))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
