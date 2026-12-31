import { useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { Outlet, useLocation } from 'react-router';
import { useLiveUpdates } from '@/api/live';
import { queries, useMe } from '@/api/queries';
import { Icon } from '@/components/Icon';
import { FriendsBar } from './FriendsBar';
import { Menu } from './Menu';
import { TopBar } from './TopBar';
import styles from './Shell.module.css';

export function Shell() {
  const me = useMe();
  const { pathname } = useLocation();
  const { data: friends } = useQuery(queries.friends);
  const [side, setSide] = useState<'menu' | 'friends'>();
  const content = useRef<HTMLElement>(null);
  const first = useRef(true);
  useLiveUpdates(me.id);

  const [shown, setShown] = useState(pathname);
  if (shown !== pathname) {
    setShown(pathname);
    setSide(undefined);
  }

  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    content.current?.scrollTo(0, 0);
    content.current?.focus({ preventScroll: true });
  }, [pathname]);

  useEffect(() => {
    if (!side) return;
    const close = (e: KeyboardEvent) => { if (e.key === 'Escape') setSide(undefined); };
    window.addEventListener('keydown', close);
    return () => { window.removeEventListener('keydown', close); };
  }, [side]);

  const flip = (which: 'menu' | 'friends') => { setSide(side === which ? undefined : which); };
  return (
    <div className={styles.shell} data-open={side}>
      <a className={styles.skip} href="#content">Skip to content</a>
      <TopBar menuOpen={side === 'menu'} onMenu={() => { flip('menu'); }} />
      <Menu className={styles.left} />
      <main id="content" className={styles.content} ref={content} tabIndex={-1}><Outlet /></main>
      <FriendsBar className={styles.right} />
      <button type="button" className={styles.friends} aria-expanded={side === 'friends'} onClick={() => { flip('friends'); }}>
        <Icon name={side === 'friends' ? 'close' : 'group'} size={26} />
        <span className="hidden">Friends</span>
        <b aria-hidden="true">{friends?.filter((u) => u.state !== 'offline').length ?? ''}</b>
      </button>
      {side && <button type="button" className={styles.shade} aria-label="Close" onClick={() => { setSide(undefined); }} />}
    </div>
  );
}
