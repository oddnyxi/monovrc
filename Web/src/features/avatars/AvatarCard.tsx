import type { ReactNode } from 'react';
import { Link } from 'react-router';
import type { Avatar } from '@/api/types';
import { Picture } from '@/components/Picture';
import styles from './Avatars.module.css';

export const AvatarCards = ({ children }: { children: ReactNode }) => <ul className={styles.cards}>{children}</ul>;

export function AvatarCard({ avatar: a, big = false, children }: { avatar: Avatar; big?: boolean; children?: ReactNode }) {
  return (
    <li className={big ? `${styles.card} ${styles.big}` : styles.card}>
      <Link className={styles.shot} to={`/avatars/${a.id}`} tabIndex={-1} aria-hidden="true"><Picture url={big ? a.imageUrl : a.thumbnailImageUrl} name={a.name} /></Link>
      <div>
        <h3><Link to={`/avatars/${a.id}`}>{a.name}</Link></h3>
        <small>{/^usr_0+-/.test(a.authorId) ? a.authorName : <Link to={`/people/${a.authorId}`}>{a.authorName}</Link>}{a.releaseStatus === 'private' && ' — Private'}{a.pendingUpload && ' — Nothing uploaded yet'}</small>
        {a.description && <p>{a.description}</p>}
        {children}
      </div>
    </li>
  );
}
