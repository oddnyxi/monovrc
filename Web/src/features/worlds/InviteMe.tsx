import { api } from '@/api/client';
import { useAction } from '@/api/queries';
import { Button } from '@/components/Button';

export function useInviteMe() {
  return useAction((location: string) => api('POST', `/invite/myself/to/${encodeURIComponent(location)}`), {
    refresh: [], done: 'Invite sent to your game',
  });
}

export function InviteMe({ location, small }: { location: () => string; small?: boolean }) {
  const invite = useInviteMe();
  return <Button look="outline" small={small} disabled={invite.isPending} onClick={() => { invite.mutate(location()); }}>Invite Me</Button>;
}
