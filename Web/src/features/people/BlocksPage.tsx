import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api } from '@/api/client';
import { queries, useAction } from '@/api/queries';
import type { Moderation } from '@/api/types';
import { Button } from '@/components/Button';
import { Fold, Page, Waiting } from '@/components/Layout';
import { BRAND } from '@/components/Brand';
import { count, day } from '@/lib/format';
import styles from './Blocks.module.css';

function Entry({ moderation: m }: { moderation: Moderation }) {
  const undo = useAction(
    () => api('PUT', '/auth/user/unplayermoderate', { body: { moderated: m.targetUserId, type: m.type } }),
    { refresh: [queries.moderations.queryKey] },
  );
  return (
    <li>
      <span><Link to={`/people/${m.targetUserId}`}>{m.targetDisplayName}</Link><small>since {day(m.created)}</small></span>
      <Button look="outline" disabled={undo.isPending} onClick={() => { undo.mutate(); }}>{m.type === 'block' ? 'Unblock' : 'Unmute'}</Button>
    </li>
  );
}

export function BlocksPage() {
  const { data } = useQuery(queries.moderations);
  if (!data) return <Waiting />;
  return (
    <Page>
      <title>{`Blocks & Mutes - ${BRAND}`}</title>
      <h1 className="hidden">Blocks & Mutes</h1>
      {(['block', 'mute'] as const).map((type) => {
        const list = data.filter((m) => m.type === type);
        return (
          <Fold key={type} title={count(list.length, type)}>
            {list.length ? <ul className={styles.list}>{list.map((m) => <Entry key={m.id} moderation={m} />)}</ul>
              : <p className="quiet">Nobody. You can {type} someone from their page here, or in the game.</p>}
          </Fold>
        );
      })}
    </Page>
  );
}
