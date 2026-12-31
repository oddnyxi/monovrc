import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { queries } from '@/api/queries';
import type { User } from '@/api/types';
import { ButtonLink } from '@/components/Button';
import { Icon } from '@/components/Icon';
import { Badge, Empty, Page, Title, Waiting } from '@/components/Layout';
import { People, PersonRow } from '@/components/Person';
import { Picture } from '@/components/Picture';
import { InviteMe } from '@/features/worlds/InviteMe';
import { ACCESS, placeOf } from '@/lib/format';
import styles from './Locations.module.css';

function Location({ location, friends }: { location: string; friends: User[] }) {
  const place = placeOf(location);
  const { data: world } = useQuery({ ...queries.world(place?.worldId ?? ''), throwOnError: false });
  if (!place) return null;
  const name = world?.name ?? 'A world';
  return (
    <li className={styles.location}>
      <Link className={styles.shot} to={`/worlds/${place.worldId}`} tabIndex={-1} aria-hidden="true"><Picture url={world?.thumbnailImageUrl ?? ''} name={name} /></Link>
      <div className={styles.about}>
        <h3>
          <Badge>{friends.length}<Icon name="group" size={14} /></Badge>{' '}
          <Link to={`/worlds/${place.worldId}`}>{name}</Link> : <Badge>{place.region}</Badge> {ACCESS[place.access]}
        </h3>
        {world?.description && <p>{world.description}</p>}
        <div><InviteMe location={() => location} small /></div>
      </div>
      <div className={styles.who}><People>{friends.map((u) => <PersonRow key={u.id} user={u} />)}</People></div>
    </li>
  );
}

export function FriendLocations() {
  const { data: friends } = useQuery(queries.friends);
  if (!friends) return <Waiting />;
  const places = new Map<string, User[]>();
  for (const u of friends) {
    if (placeOf(u.location)) places.set(u.location, [...(places.get(u.location) ?? []), u]);
  }
  if (!places.size) {
    return (
      <Empty title="No friends in a world right now" action={!friends.length && <ButtonLink look="main" to="/search">Find People</ButtonLink>}>
        {friends.length ? 'When a friend enters a world you may join, it shows up here.' : 'Find someone you know and send them a friend request.'}
      </Empty>
    );
  }
  return (
    <ul className={styles.list}>
      {[...places].sort((a, b) => b[1].length - a[1].length).map(([location, who]) => <Location key={location} location={location} friends={who} />)}
    </ul>
  );
}

export function LocationsPage() {
  return <Page><Title name="Friend Locations" light /><FriendLocations /></Page>;
}
