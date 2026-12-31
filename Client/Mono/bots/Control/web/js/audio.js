// SPDX-License-Identifier: GPL-3.0-only
import { send, toast } from './core.js';
export async function decode(file) {
  const ctx = new AudioContext(); let src; try { src = await ctx.decodeAudioData(await file.arrayBuffer()); } catch { throw new Error("it isn't audio that can be read here"); } finally { ctx.close(); } if (src.duration > 1200) throw new Error("it's longer than 20 minutes"); return src;
}
export async function encode(src, volume) {
  if (!window.AudioEncoder) throw new Error('this browser has no Opus encoder; use the Nebula Bots window, Chrome or Edge');
  const off = new OfflineAudioContext(2, Math.max(960, Math.ceil(src.duration * 48000)), 48000); const s = off.createBufferSource(); s.buffer = src; const gain = off.createGain(); gain.gain.value = volume; s.connect(gain).connect(off.destination); s.start(); const mix = await off.startRendering(); const [left, right] = [mix.getChannelData(0), mix.getChannelData(1)]; const parts = []; let failed;
  const enc = new AudioEncoder({ output: c => { const b = new Uint8Array(2 + c.byteLength); b[0] = c.byteLength & 255; b[1] = c.byteLength >> 8; c.copyTo(b.subarray(2)); parts.push(b); }, error: e => { failed = e; } }); enc.configure({ codec: 'opus', sampleRate: 48000, numberOfChannels: 2, bitrate: 128000, opus: { frameDuration: 20000 } });
  for (let i = 0; i < left.length; i += 960) { const data = new Float32Array(1920); data.set(left.subarray(i, i + 960)); data.set(right.subarray(i, i + 960), 960); const a = new AudioData({ format: 'f32-planar', sampleRate: 48000, numberOfFrames: 960, numberOfChannels: 2, timestamp: i / 48 * 1000, data }); enc.encode(a); a.close(); }
  await enc.flush(); enc.close(); if (failed) throw failed; return new Promise((ok, no) => { const r = new FileReader(); r.onload = () => ok(r.result.split(',')[1]); r.onerror = no; r.readAsDataURL(new Blob(parts)); });
}
export async function play(files, { ids, queue, loop, volume, tell }) { for (const f of files) { tell(`Getting ${f.name} ready`); try { await send('voice', { ids, name: f.name.replace(/\.[^.]+$/, ''), queue, loop, frames: await encode(await decode(f), volume) }); queue = true; } catch (e) { toast(`${f.name} can't be played: ${e.message}`, true); } } }
