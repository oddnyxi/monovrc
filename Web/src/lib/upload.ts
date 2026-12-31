import SparkMD5 from 'spark-md5';
import { api } from '@/api/client';
import type { FileRecord, UploadLimits } from '@/api/types';
import { size } from './format';

const PART = 32 << 20;
const READ = 4 << 20;

export type Kind = 'avatar' | 'world';
export interface Bundle {
  kind: Kind;
  unity: string;
}

export async function inspect(file: File, limits: UploadLimits): Promise<Bundle> {
  const extension = /\.(vrca|vrcw)$/i.exec(file.name)?.[1]?.toLowerCase();
  if (!extension) throw new Error('Choose a .vrca file for an avatar, or a .vrcw file for a world.');
  const kind: Kind = extension === 'vrca' ? 'avatar' : 'world';
  const max = kind === 'avatar' ? limits.maxAvatarBytes : limits.maxWorldBytes;
  if (file.size > max) throw new Error(`This file is ${size(file.size)}. The limit is ${size(max)}.`);
  if (limits.usedBytes + file.size > limits.maxBytes) {
    throw new Error('Your storage is full. Delete something first.');
  }
  const head = new TextDecoder('latin1').decode(await file.slice(0, 128).arrayBuffer());
  const unity = head.startsWith('UnityFS\0') ? head.slice(12).split('\0')[1] : undefined;
  if (!unity) throw new Error("This isn't a Unity asset bundle, so the game can't load it.");
  const release = (v: string) => v.split('.').slice(0, 2).map(Number) as [number, number];
  const [major, minor] = release(unity);
  const [gameMajor, gameMinor] = release(limits.unityVersion);
  if (major > gameMajor || (major === gameMajor && minor > gameMinor)) {
    throw new Error(`This was built with Unity ${unity}. The game runs ${limits.unityVersion} and can't open it.`);
  }
  return { kind, unity };
}

async function md5(data: Blob, progress: (done: number) => void) {
  const hash = new SparkMD5.ArrayBuffer();
  for (let at = 0; at < data.size; at += READ) {
    hash.append(await data.slice(at, at + READ).arrayBuffer());
    progress(Math.min(1, (at + READ) / data.size));
  }
  return btoa(hash.end(true));
}

function send(url: string, data: Blob, progress: (sent: number) => void) {
  return new Promise<string>((resolve, reject) => {
    const request = new XMLHttpRequest();
    request.open('PUT', new URL(url, location.href).pathname);
    request.upload.onprogress = (e) => { progress(e.loaded); };
    request.onload = () => {
      const etag = request.getResponseHeader('etag');
      if (request.status === 200 && etag) resolve(etag);
      else reject(new Error('The upload was refused. Try again.'));
    };
    request.onerror = () => { reject(new Error('The connection broke while uploading. Try again.')); };
    request.send(data);
  });
}

export async function uploadFile(
  data: Blob, name: string, extension: string, progress: (done: number) => void = () => undefined,
): Promise<string> {
  const record = await api<FileRecord>('POST', '/file', { body: { name, extension } });
  try {
    const fileMd5 = await md5(data, (p) => { progress(p * 0.1); });
    const announced = await api<FileRecord>('POST', `/file/${record.id}`, {
      body: { fileMd5, fileSizeInBytes: data.size },
    });
    const at = `/file/${record.id}/${announced.versions.length - 1}/file`;
    const etags: string[] = [];
    for (let from = 0, part = 1; from < data.size; from += PART, part++) {
      const { url } = await api<{ url: string }>('PUT', `${at}/start?partNumber=${part}`);
      etags.push(await send(url, data.slice(from, from + PART), (sent) => {
        progress(0.1 + (0.9 * (from + sent)) / data.size);
      }));
    }
    const finished = await api<FileRecord>('PUT', `${at}/finish`, { body: { etags } });
    const url = finished.versions.at(-1)?.file?.url;
    if (!url) throw new Error('The server did not keep the file. Try again.');
    return url;
  } catch (e) {
    await api('DELETE', `/file/${record.id}`).catch(() => undefined);
    throw e;
  }
}

export async function crop(file: Blob, width: number, height: number): Promise<Blob> {
  const image = await createImageBitmap(file).catch(() => {
    throw new Error("That picture can't be read. Use a PNG or JPEG.");
  });
  const scale = Math.max(width / image.width, height / image.height);
  const canvas = Object.assign(document.createElement('canvas'), { width, height });
  canvas.getContext('2d')?.drawImage(
    image,
    (width - image.width * scale) / 2, (height - image.height * scale) / 2,
    image.width * scale, image.height * scale,
  );
  return new Promise((resolve, reject) => {
    canvas.toBlob((b) => { if (b) resolve(b); else reject(new Error('That picture could not be converted.')); },
      'image/jpeg', 0.9);
  });
}
