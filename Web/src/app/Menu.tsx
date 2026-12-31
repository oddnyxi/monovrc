import { useQuery } from '@tanstack/react-query';
import { Link, NavLink } from 'react-router';
import { queries, useMe } from '@/api/queries';
import { Icon, type IconName } from '@/components/Icon';
import { Dot } from '@/components/Person';
import { faceOf, Picture } from '@/components/Picture';
import { useSignOut } from '@/features/settings/useSignOut';
import { placeOf } from '@/lib/format';
import styles from './Menu.module.css';

const LINKS: [to: string, name: string, icon: IconName][] = [
  ['/locations', 'Join Friends', 'ticket'],
  ['/download', 'Download', 'download'],
  ['/worlds', 'Discover Worlds', 'globe'],
  ['/worlds/mine', 'My Worlds', 'upload'],
  ['/avatars', 'Avatars', 'avatar'],
  ['/groups', 'Groups', 'group'],
  ['/blocks', 'Blocks & Mutes', 'mute'],
];

export function Menu({ className }: { className?: string }) {
  const me = useMe();
  const signOut = useSignOut();
  const { data: friends } = useQuery(queries.friends);
  const joinable = friends?.filter((u) => placeOf(u.location)).length ?? 0;
  return (
    <aside className={className} aria-label="You">
      <div className={styles.you}>
        <p className={styles.name}><Dot user={me} /><Link to={`/people/${me.id}`}>{me.displayName}</Link></p>
        <Link className={styles.status} to="/settings">{me.statusDescription || 'Set a status'}</Link>
        <Link className={styles.card} to={`/people/${me.id}`}>
          <Picture url={faceOf(me, true)} name={me.displayName} />
          <span>Go To Profile</span>
        </Link>
      </div>
      <nav className={styles.links} aria-label="Main">
        {LINKS.map(([to, name, icon]) => (
          <NavLink key={to} to={to} end>
            <Icon name={icon} size={24} />
            <span>{name}{to === '/locations' && joinable > 0 && <b>{joinable}</b>}</span>
            <Icon name="forward" size={18} />
          </NavLink>
        ))}
        <NavLink className={styles.narrow} to="/upload"><Icon name="cloud" size={24} /><span>Upload</span><Icon name="forward" size={18} /></NavLink>
        <button type="button" className={styles.narrow} onClick={() => { signOut.mutate(); }}><Icon name="exit" size={24} /><span>Logout</span><i /></button>
      </nav>
      <p className={styles.foot}>Not affiliated with VRChat Inc.</p>
    </aside>
  );
}
