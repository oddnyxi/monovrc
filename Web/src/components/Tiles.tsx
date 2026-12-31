import { useRef, type ReactNode } from 'react';
import { Link } from 'react-router';
import type { Build } from '@/api/types';
import { PLATFORM } from '@/lib/format';
import { Icon } from './Icon';
import { Facts, type Fact } from './Layout';
import { Picture } from './Picture';
import styles from './Tiles.module.css';

export function Platforms({ builds }: { builds: Build[] }) {
  const on = [...new Set(builds.map((b) => b.platform))].sort().reverse();
  return <span className={styles.platforms}>{on.map((p) => <i key={p} data-platform={p}>{PLATFORM[p]}</i>)}</span>;
}

export const Tiles = ({ children }: { children: ReactNode }) => <ul className={styles.tiles}>{children}</ul>;

interface TileProps {
  to: string;
  url: string;
  name: string;
  builds: Build[];
  facts: Fact[];
}

export function Tile({ to, url, name, builds, facts }: TileProps) {
  return (
    <li className={styles.tile}>
      <Link className={styles.top} to={to}>
        <span className={styles.shot}><Picture url={url} name={name} /><Platforms builds={builds} /></span>
        <h3>{name}</h3>
      </Link>
      <div className={styles.facts}><Facts items={facts} /></div>
    </li>
  );
}

export function Shelf({ label, children }: { label: string; children: ReactNode }) {
  const row = useRef<HTMLUListElement>(null);
  const move = (by: number) => {
    const list = row.current;
    if (list) list.scrollBy({ left: by * list.clientWidth * 0.8, behavior: 'smooth' });
  };
  return (
    <div className={styles.shelf}>
      <button type="button" className={styles.arrow} aria-label={`${label}: back`} onClick={() => { move(-1); }}><Icon name="back" size={24} /></button>
      <ul ref={row} className={styles.track}>{children}</ul>
      <button type="button" className={styles.arrow} aria-label={`${label}: forward`} onClick={() => { move(1); }}><Icon name="forward" size={24} /></button>
    </div>
  );
}

interface ShelfCardProps {
  to: string;
  url: string;
  name: string;
  people: number;
  builds: Build[];
  about: ReactNode;
  corner?: ReactNode;
}

export function ShelfCard({ to, url, name, people, builds, about, corner }: ShelfCardProps) {
  return (
    <li className={styles.shelfCard}>
      <Link to={to} aria-label={name} className={styles.cover}><Picture url={url} name={name} /></Link>
      {corner}
      <div className={styles.caption}>
        <p><b>{name}</b><span><Icon name="user" size={14} />{people}</span></p>
        <div className={styles.more}>{about}<Platforms builds={builds} /></div>
      </div>
    </li>
  );
}
