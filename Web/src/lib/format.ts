import type { User } from '@/api/types';

export const count = (n: number, one: string, more = `${one}s`) => `${n} ${n === 1 ? one : more}`;

export const day = (iso: string) =>
  new Date(iso.length === 10 ? `${iso}T12:00` : iso).toLocaleDateString([], {
    year: 'numeric', month: 'long', day: 'numeric',
  });

export const moment = (iso: string) =>
  new Date(iso).toLocaleString([], { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });

export function size(bytes: number) {
  if (bytes >= 1 << 30) return `${(bytes / (1 << 30)).toFixed(1)} GB`;
  if (bytes >= 1 << 20) return `${Math.round(bytes / (1 << 20))} MB`;
  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}

export const PLATFORM = { standalonewindows: 'PC', android: 'Quest' } as const;

export const shortDay = (iso: string) =>
  new Date(iso.length === 10 ? `${iso}T12:00` : iso).toLocaleDateString([], { year: 'numeric', month: 'short', day: '2-digit' });

export type Access = 'public' | 'friends+' | 'friends' | 'invite+' | 'invite';

export const ACCESS: Record<Access, string> = {
  public: 'Public',
  'friends+': 'Friends+',
  friends: 'Friends',
  'invite+': 'Invite+',
  invite: 'Invite',
};

export const REGIONS = { us: 'USW', use: 'USE', eu: 'EU', jp: 'JP' } as const;
export type Region = keyof typeof REGIONS;

export interface Place {
  worldId: string;
  number: string;
  access: Access;
  region: string;
}

export function placeOf(location: string): Place | undefined {
  if (!/^wr?ld_/.test(location)) return undefined;
  const at = location.indexOf(':');
  if (at < 0) return undefined;
  const instance = location.slice(at + 1);
  const access: Access =
    instance.includes('~hidden(') ? 'friends+'
    : instance.includes('~friends(') ? 'friends'
    : instance.includes('~private(') ? (instance.includes('~canRequestInvite') ? 'invite+' : 'invite')
    : 'public';
  const region = /~region\((\w+)\)/.exec(instance)?.[1] ?? 'us';
  return {
    worldId: location.slice(0, at), number: instance.split('~')[0] ?? '', access,
    region: region in REGIONS ? REGIONS[region as Region] : region.toUpperCase(),
  };
}

const NONCE_BYTES = 16;

export function newLocation(worldId: string, owner: string, access: Access, region: Region) {
  const number = 10_000 + Math.floor(Math.random() * 89_999);
  const who = {
    public: '', 'friends+': `~hidden(${owner})`, friends: `~friends(${owner})`,
    'invite+': `~private(${owner})~canRequestInvite`, invite: `~private(${owner})`,
  }[access];
  const secret = [...crypto.getRandomValues(new Uint8Array(NONCE_BYTES))].map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${worldId}:${number}${who}~region(${region})${who && `~nonce(${secret})`}`;
}

export type Rank = 'visitor' | 'new' | 'user' | 'known' | 'trusted';

export function rankOf(tags: string[] = []): Rank {
  if (tags.includes('system_trust_veteran')) return 'trusted';
  if (tags.includes('system_trust_trusted')) return 'known';
  if (tags.includes('system_trust_known')) return 'user';
  return tags.includes('system_trust_basic') ? 'new' : 'visitor';
}

export const authorTags = (tags: string[]) =>
  tags.filter((t) => t.startsWith('author_tag_')).map((t) => t.slice('author_tag_'.length).replaceAll('_', ' '));

export const worldOf = (u: User) => placeOf(u.location)?.worldId;

export function localPath(url: string | undefined) {
  if (!url || url.endsWith('/image/blank.png')) return undefined;
  return new URL(url, location.href).pathname;
}
