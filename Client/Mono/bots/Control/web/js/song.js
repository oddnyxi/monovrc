// SPDX-License-Identifier: GPL-3.0-only
const HZ = 100;

export function analyze(src) {
  const step = Math.floor(src.sampleRate / HZ); const n = Math.floor(src.length / step); const l = src.getChannelData(0); const r = src.numberOfChannels > 1 ? src.getChannelData(1) : l;
  const peaks = new Float32Array(n); const loud = new Float32Array(n); const onset = new Float32Array(n); const k = 1 - Math.exp(-2 * Math.PI * 160 / src.sampleRate); let low = 0; let was = 0; let wasLow = 0;
  for (let i = 0; i < n; i++) {
    let p = 0; let e = 0; let b = 0; for (let j = i * step; j < (i + 1) * step; j++) { const x = (l[j] + r[j]) / 2; low += (x - low) * k; const a = Math.abs(x); if (a > p) p = a; e += x * x; b += low * low; }
    peaks[i] = p; loud[i] = Math.sqrt(e / step); const now = Math.log(1e-4 + loud[i]); const nowLow = Math.log(1e-4 + Math.sqrt(b / step)); onset[i] = Math.max(0, now - was) + 2 * Math.max(0, nowLow - wasLow); was = now; wasLow = nowLow;
  }
  onset[0] = 0; return { seconds: src.duration, peaks, loud, ...beats(onset) };
}

export function beats(onset) {
  const n = onset.length; let mean = 0; for (const x of onset) mean += x; mean /= n || 1; if (n < 4 * HZ || mean < 1e-4) return { bpm: 0, beat: 0 };
  const x = onset.map(v => v - mean); let best = 0; let lag = 0;
  for (let d = Math.floor(HZ * 60 / 190); d <= HZ * 60 / 65; d++) {
    let s = 0; for (const m of [1, 2, 4]) { let a = 0; for (let i = d * m; i < n; i++) a += x[i] * x[i - d * m]; s += a / (n - d * m); }
    s *= Math.exp(-0.5 * (Math.log2(HZ * 60 / d / 125) / 0.7) ** 2);
    if (s > best) { best = s; lag = d; }
  }
  if (!lag) return { bpm: 0, beat: 0 };
  const guess = HZ * 60 / lag; const fold = bpm => { const p = HZ * 60 / bpm; const bins = new Float32Array(48); for (let i = 0; i < n; i++) if (onset[i] > mean) bins[Math.floor((i % p) / p * 48) % 48] += onset[i]; let top = 0; let at = 0; for (let b = 0; b < 48; b++) { const v = bins[b] + (bins[(b + 1) % 48] + bins[(b + 47) % 48]) / 2; if (v > top) { top = v; at = b; } } return [top, (at + 0.5) / 48 * 60 / bpm]; };
  let bpm = guess; let top = 0; let beat = 0; const span = guess * 0.04; for (let b = guess - span; b <= guess + span; b += 0.02) { const [s, at] = fold(b); if (s > top * 1.0001) { top = s; bpm = b; beat = at; } }
  const round = Math.round(bpm); if (Math.abs(round - bpm) < 0.06) { const [s, at] = fold(round); if (s > top * 0.97) { bpm = round; beat = at; } }
  return { bpm: Math.round(bpm * 100) / 100, beat: Math.round(beat * 1000) / 1000 };
}

const CALM = ['ring', 'wave', 'halo', 'helix', 'clover', 'heart', 'arc']; const WILD = ['tornado', 'galaxy', 'sphere', 'atom', 'star', 'counter', 'pulse', 'swarm', 'bounce'];
export function draft(song, bpm, beat, base, random = Math.random) {
  const bar = bpm ? 240 / bpm : 2; const len = bar * Math.max(1, Math.round(8 / bar)); const parts = []; for (let t = bpm ? beat % bar : 0; t < song.seconds - 1; t += len) { let e = 0; let c = 0; for (let i = Math.floor(t * HZ); i < Math.min(song.loud.length, (t + len) * HZ); i++) { e += song.loud[i]; c++; } parts.push({ t, e: e / (c || 1) }); }
  const sorted = parts.map(p => p.e).sort((a, b) => a - b); const lo = sorted[0] || 0; const hi = sorted[sorted.length - 1] || 1; let last = ''; let spin = 1; let before = 0;
  return parts.map((p, i) => {
    const e = hi > lo * 1.05 ? (p.e - lo) / (hi - lo) : 0.5; const from = e > 0.55 ? WILD : CALM; let style; do style = from[Math.floor(random() * from.length)]; while (style === last); last = style; if (random() < 0.35) spin = -spin;
    const k = { ...base, t: i ? Math.round(p.t * 1000) / 1000 : 0, style, smooth: i > 0 && Math.abs(e - before) < 0.3, radius: Math.round((2.4 + e * 3.2) * 10) / 10, rpm: spin * Math.round(3 + e * 15), hop: bpm && e > 0.6 ? Math.round(e * 4) / 10 : 0 }; before = e; return k;
  });
}
