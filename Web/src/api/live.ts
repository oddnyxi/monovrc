import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useToast } from '@/components/Toasts';
import { describe } from '@/lib/notifications';
import type { Notification, User } from './types';

const RETRY_MS = 4000;
const GATHER_MS = 200;

export function useLiveUpdates(me: string | undefined) {
  const client = useQueryClient();
  const toast = useToast();

  useEffect(() => {
    if (!me) return;
    let socket: WebSocket | undefined;
    let retry: number | undefined;
    let gather: number | undefined;

    const refresh = () => {
      clearTimeout(gather);
      gather = window.setTimeout(() => {
        void client.invalidateQueries({ predicate: (q) => q.meta?.live === true });
      }, GATHER_MS);
    };
    const announce = (type: string, content: Partial<Notification> & { user?: User }) => {
      if (type === 'notification' && content.senderUserId !== me) toast(describe(content as Notification));
      if (type === 'friend-add' && content.user) toast(`You and ${content.user.displayName} are friends now`);
      if (type === 'friend-online' && content.user) toast(`${content.user.displayName} is in the game`);
    };
    const connect = () => {
      const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
      socket = new WebSocket(`${scheme}://${location.host}/_pipeline`);
      socket.onmessage = (e: MessageEvent<string>) => {
        const { type, content } = JSON.parse(e.data) as { type: string; content: string };
        announce(type, JSON.parse(content) as Partial<Notification>);
        refresh();
      };
      socket.onclose = () => {
        retry = window.setTimeout(() => {
          void client.invalidateQueries({ queryKey: ['me'] });
          refresh();
          connect();
        }, RETRY_MS);
      };
    };
    connect();
    return () => {
      clearTimeout(retry);
      clearTimeout(gather);
      if (socket) {
        socket.onclose = null;
        socket.close();
      }
    };
  }, [me, client, toast]);
}
