import type { Notification } from '@/api/types';

export interface Details {
  worldId?: string;
  worldName?: string;
  inviteMessage?: string;
  requestMessage?: string;
  responseMessage?: string;
}

export function details(n: Notification): Details {
  if (typeof n.details !== 'string') return n.details as Details;
  try {
    return JSON.parse(n.details) as Details;
  } catch {
    return {};
  }
}

export function action(n: Notification): string {
  switch (n.type) {
    case 'friendRequest': return 'wants to be your friend';
    case 'invite': return `invited you to ${details(n).worldName ?? 'a world'}`;
    case 'requestInvite': return 'asked for an invite';
    case 'inviteResponse': return 'answered your invite';
    case 'requestInviteResponse': return 'answered your request';
  }
}

export const describe = (n: Notification) => `${n.senderUsername} ${action(n)}`;

export function message(n: Notification): string {
  const d = details(n);
  return d.inviteMessage ?? d.requestMessage ?? d.responseMessage ?? n.message;
}
