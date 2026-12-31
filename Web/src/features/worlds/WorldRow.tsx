import { Link } from 'react-router';
import type { World } from '@/api/types';
import { Icon, type IconName } from '@/components/Icon';
import { Badge } from '@/components/Layout';
import { Picture } from '@/components/Picture';
import { authorTags, PLATFORM, shortDay } from '@/lib/format';
import styles from './WorldRow.module.css';

export function WorldRow({ world: w }: { world: World }) {
  const tags = authorTags(w.tags);
  const facts: [icon: IconName, name: string, value: string | number][] = [
    ['user', 'Players', w.occupants],
    ['star', 'Favorites', w.favorites],
    ['group', 'Capacity', w.capacity],
    ['globe', 'Works On', [...new Set(w.unityPackages.map((p) => PLATFORM[p.platform]))].join(', ') || '-'],
    ['plus', 'Created', shortDay(w.created_at)],
    ['calendar', 'Published', shortDay(w.publicationDate)],
    ['cloud', 'Updated', shortDay(w.updated_at)],
    ['info', 'Version', w.version],
  ];
  return (
    <article className={styles.world}>
      <Link className={styles.shot} to={`/worlds/${w.id}`} tabIndex={-1} aria-hidden="true"><Picture url={w.thumbnailImageUrl} name={w.name} /></Link>
      <div className={styles.about}>
        <h3><Link to={`/worlds/${w.id}`}>{w.name}</Link> <small>— {w.authorName}</small></h3>
        <dl>{facts.map(([icon, name, value]) => <div key={name}><dt><Icon name={icon} size={14} />{name}</dt><dd>{value}</dd></div>)}</dl>
        {tags.length > 0 && <p>{tags.map((t) => <Badge key={t}><Icon name="tag" size={11} />{t}</Badge>)}</p>}
      </div>
    </article>
  );
}
