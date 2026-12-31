import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router';
import { queries } from '@/api/queries';
import { Logo } from '@/components/Brand';
import { Icon } from '@/components/Icon';
import { useSignOut } from '@/features/settings/useSignOut';
import styles from './TopBar.module.css';

export function TopBar({ menuOpen, onMenu }: { menuOpen: boolean; onMenu: () => void }) {
  const navigate = useNavigate();
  const signOut = useSignOut();
  const { data: notifications } = useQuery(queries.notifications);
  const waiting = notifications?.length ?? 0;
  const search = (data: FormData) => {
    const wanted = String(data.get('search') ?? '').trim();
    if (wanted) void navigate(`/search/${encodeURIComponent(wanted)}`);
  };
  return (
    <header className={styles.bar}>
      <div className={styles.start}>
        <button type="button" className={`${styles.round} ${styles.menu}`} aria-label="Menu" aria-expanded={menuOpen} onClick={onMenu}><Icon name="menu" size={22} /></button>
        <Link className={styles.logo} to="/"><Logo /></Link>
        <Link className={styles.round} to="/inbox" aria-label={waiting ? `Messages, ${waiting} waiting` : 'Messages'}>
          <Icon name="mail" size={22} />{waiting > 0 && <b>{waiting}</b>}
        </Link>
        <Link className={styles.round} to="/settings" aria-label="Settings"><Icon name="gear" size={24} /></Link>
      </div>
      <form className={styles.search} role="search" onSubmit={(e) => { e.preventDefault(); search(new FormData(e.currentTarget)); }}>
        <Icon name="search" size={22} />
        <input type="search" name="search" placeholder="Search..." aria-label="Search people, worlds, avatars and groups" />
      </form>
      <nav className={styles.links} aria-label="More">
        <Link to="/groups">Groups</Link>
        <Link to="/upload">Upload</Link>
        <Link className={styles.lit} to="/download">Get the Mod</Link>
      </nav>
      <button type="button" className={styles.out} disabled={signOut.isPending} onClick={() => { signOut.mutate(); }}><Icon name="exit" size={18} />Logout</button>
    </header>
  );
}
