import { useQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { queries } from '@/api/queries';
import type { User } from '@/api/types';
import { ACCESS, placeOf, rankOf } from '@/lib/format';
import { Badge } from './Layout';
import { faceOf, Picture } from './Picture';
import styles from './Person.module.css';

const STATUS: Record<User['status'], string> = {
  'join me': 'Join Me', active: 'Online', 'ask me': 'Ask Me', busy: 'Do Not Disturb', offline: 'Offline',
};

export function Dot({ user }: { user: Pick<User, 'status' | 'state'> }) {
  const status = user.state === 'offline' ? 'offline' : user.status;
  return <i className={styles.dot} data-status={status} title={STATUS[status]}><span className="hidden">{STATUS[status]}</span></i>;
}

export const Name = ({ user }: { user: User }) => (
  <span className={styles.name}><Dot user={user} /><Link to={`/people/${user.id}`}>{user.displayName}</Link></span>
);

export const whereIs = (user: User) =>
  user.state === 'offline' ? 'Offline' : user.state === 'active' ? 'On the Website' : placeOf(user.location) ? 'In-World' : 'In a Private World';

export function Face({ user, big = false }: { user: User; big?: boolean }) {
  return (
    <Link className={styles.face} data-friend={user.isFriend} to={`/people/${user.id}`} tabIndex={-1} aria-hidden="true">
      <Picture url={faceOf(user, big)} name={user.displayName} />
    </Link>
  );
}

export function PersonRow({ user, about, children }: { user: User; about?: ReactNode; children?: ReactNode }) {
  return (
    <li className={styles.row} data-rank={rankOf(user.tags)}>
      <Face user={user} />
      <div className={styles.text}><Name user={user} />{about && <span className={styles.about}>{about}</span>}</div>
      {children}
    </li>
  );
}

export function Whereabouts({ user, children }: { user: User; children?: ReactNode }) {
  const place = placeOf(user.location);
  const { data: worlds } = useQuery(queries.worlds());
  if (!place) return null;
  const world = worlds?.find((w) => w.id === place.worldId);
  const name = world?.name ?? 'A world';
  return (
    <div className={styles.place}>
      <Link to={`/worlds/${place.worldId}`} tabIndex={-1} aria-hidden="true"><Picture url={world?.thumbnailImageUrl ?? ''} name={name} /></Link>
      <div>
        <Link className={styles.world} to={`/worlds/${place.worldId}`}>{name}</Link>
        <div className={styles.how}><Badge>{place.region}</Badge>{ACCESS[place.access]}{children}</div>
      </div>
    </div>
  );
}

export function PersonCard({ user, children }: { user: User; children?: ReactNode }) {
  return (
    <li className={styles.card} data-rank={rankOf(user.tags)}>
      <Face user={user} />
      <div className={styles.text}>
        <Name user={user} />
        <span className={styles.about}>{user.statusDescription || whereIs(user)}</span>
      </div>
      <Whereabouts user={user}>{children}</Whereabouts>
    </li>
  );
}

export const People = ({ children }: { children: ReactNode }) => <ul className={styles.people}>{children}</ul>;
