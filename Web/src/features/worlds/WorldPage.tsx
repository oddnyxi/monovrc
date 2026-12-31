import { useQuery } from '@tanstack/react-query';
import { Fragment } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { api } from '@/api/client';
import { isAdmin, isStaff, queries, useAction, useFavorite, useMe } from '@/api/queries';
import type { Instance } from '@/api/types';
import { Button, Buttons, ButtonLink } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Icon } from '@/components/Icon';
import { Badge, Columns, Facts, Note, Page, Panel, Prose, Tag, Title, Waiting } from '@/components/Layout';
import { Picture } from '@/components/Picture';
import { useToast } from '@/components/Toasts';
import { EditContent } from '@/features/upload/EditContent';
import { ACCESS, authorTags, count, day, PLATFORM, placeOf } from '@/lib/format';
import { InviteMe } from './InviteMe';
import { Launch } from './Launch';
import styles from './Worlds.module.css';

const NAMED = 6;

function Open({ instance: i }: { instance: Instance }) {
  const place = placeOf(i.id);
  const named = i.users.slice(0, NAMED);
  const others = i.n_users - named.length;
  return (
    <li className={styles.instance}>
      <header><Badge>{i.n_users} / {i.capacity}</Badge>{place && ACCESS[place.access]}<Badge>{place?.region}</Badge></header>
      <p>
        {named.length
          ? named.map((u, n) => <Fragment key={u.id}>{n > 0 && ', '}<Link to={`/people/${u.id}`}>{u.displayName}</Link></Fragment>)
          : 'Nobody you can see'}
        {named.length > 0 && others > 0 && ` and ${others} more`}
      </p>
      <div><InviteMe location={() => i.id} small /></div>
    </li>
  );
}

function ShareLink() {
  const toast = useToast();
  const copy = () => {
    navigator.clipboard.writeText(location.href).then(() => { toast('Link copied'); }, () => { toast("The link couldn't be copied", 'bad'); });
  };
  return <button type="button" onClick={copy}><Icon name="link" />Copy Link</button>;
}

export function WorldPage() {
  const { id = '' } = useParams();
  const me = useMe();
  const navigate = useNavigate();
  const { data: world } = useQuery(queries.world(id));
  const { data: instances } = useQuery(queries.instances(id));
  const { isFavorite, toggle } = useFavorite('world', id);
  const remove = useAction(() => api('DELETE', `/worlds/${id}`), {
    refresh: [['worlds']], done: 'World deleted', onDone: () => void navigate('/worlds'),
  });
  if (!world) return <Waiting />;
  const mine = world.authorId === me.id;
  const tags = authorTags(world.tags);
  const platforms = [...new Set(world.unityPackages.map((p) => PLATFORM[p.platform]))];
  return (
    <Page>
      <div className={styles.hero}><Picture url={world.imageUrl} name={world.name} /></div>
      <div className={styles.top}>
        <div className={styles.what}>
          <Title name={world.name} />
          <div className={styles.meta}>
            <span>By {/^usr_0+-/.test(world.authorId) ? world.authorName : <Link to={`/people/${world.authorId}`}>{world.authorName}</Link>}</span>
            {platforms.length > 0 && <span>{platforms.length > 1 ? 'Cross-Platform' : platforms[0]}</span>}
            {world.releaseStatus === 'private' && <span>Private</span>}
            <ShareLink />
          </div>
        </div>
        <Launch worldId={world.id} />
      </div>
      <Note>
        <p>{world.occupants ? `${count(world.occupants, 'person is', 'people are')} in this world right now. Pick an instance below to join them.` : 'Nobody is in this world right now. Launch it and invite your friends.'}</p>
      </Note>
      <Columns>
        <div className={styles.side}>
          <Panel title="Description">
            <Prose>{world.description || 'The author wrote nothing about it.'}</Prose>
            {tags.length > 0 && <div className={styles.tags}><b>Tags</b>{tags.map((t) => <Tag key={t}>{t}</Tag>)}</div>}
          </Panel>
          <Buttons>
            <Button look={isFavorite ? 'main' : undefined} disabled={toggle.isPending} onClick={() => { toggle.mutate(); }}><Icon name="star" />{isFavorite ? 'Favorited' : 'Favorite'}</Button>
            {(mine || isAdmin(me)) && <EditContent kind="world" content={world} />}
            {mine && <ButtonLink to={`/upload?for=${world.id}`}><Icon name="upload" />New Build</ButtonLink>}
            {(mine || isStaff(me)) && <Confirm button="Delete" title={`Delete ${world.name}?`} text="Its builds and picture go too. Nobody can visit it any more." yes="Delete World" onYes={() => { remove.mutate(); }} />}
          </Buttons>
        </div>
        <Panel title="Details">
          <Facts items={[
            ['user', 'Players', world.occupants],
            ['star', 'Favorites', world.favorites.toLocaleString()],
            ['group', 'Capacity', world.capacity],
            ['globe', 'Works On', platforms.join(', ')],
            ['calendar', 'Published', day(world.publicationDate)],
            ['cloud', 'Updated', day(world.updated_at)],
            ['key', 'World ID', <span className="code" key="id">{world.id}</span>],
          ]} />
        </Panel>
      </Columns>
      {instances && instances.length > 0 && (
        <Panel title="Active Instances">
          <ul className={styles.instances}>{instances.map((i) => <Open key={i.id} instance={i} />)}</ul>
        </Panel>
      )}
    </Page>
  );
}
