import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { queries } from '@/api/queries';
import type { User } from '@/api/types';
import { ButtonLink } from '@/components/Button';
import { People, PersonCard } from '@/components/Person';
import { InviteMe } from '@/features/worlds/InviteMe';
import styles from './FriendsBar.module.css';

const GROUPS: [state: User['state'], name: string][] = [
  ['online', 'Online Friends'], ['active', 'Active Friends'], ['offline', 'Offline Friends'],
];

export function FriendsBar({ className }: { className?: string }) {
  const { data: friends } = useQuery(queries.friends);
  const [search, setSearch] = useState('');
  const wanted = search.trim().toLowerCase();
  const found = friends?.filter((u) => u.displayName.toLowerCase().includes(wanted)) ?? [];
  return (
    <aside className={className} aria-label="Friends">
      <div className={styles.bar}>
        <header className={styles.head}>
          <h2>Friends</h2>
          {friends && <p>{friends.filter((u) => u.state !== 'offline').length} / {friends.length}</p>}
        </header>
        <input
          className={styles.search} type="search" placeholder="Search Friends" aria-label="Search friends"
          value={search} onChange={(e) => { setSearch(e.target.value); }}
        />
        {GROUPS.map(([state, name]) => {
          const group = found.filter((u) => u.state === state);
          return group.length > 0 && (
            <section key={state} className={styles.group}>
              <h3>{name}</h3>
              <People>{group.map((u) => <PersonCard key={u.id} user={u}><InviteMe location={() => u.location} small /></PersonCard>)}</People>
            </section>
          );
        })}
        {friends && !found.length && (
          <div className={styles.none}>
            <p>{friends.length ? 'No friend by that name.' : 'You have no friends here yet.'}</p>
            {!friends.length && <ButtonLink look="main" to="/search">Find People</ButtonLink>}
          </div>
        )}
      </div>
    </aside>
  );
}
