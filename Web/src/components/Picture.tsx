import type { User } from '@/api/types';
import { localPath } from '@/lib/format';
import styles from './Picture.module.css';

export function Picture({ url, name }: { url: string; name: string }) {
  const src = localPath(url);
  return (
    <span className={styles.picture}>
      {src ? <img src={src} alt="" loading="lazy" /> : <span aria-hidden="true">{name.charAt(0).toUpperCase()}</span>}
    </span>
  );
}

export const faceOf = (user: Partial<User>, big = false) =>
  user.userIcon || (big ? user.currentAvatarImageUrl : user.currentAvatarThumbnailImageUrl) || '';
