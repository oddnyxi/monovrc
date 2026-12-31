import { useQuery } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { queries, useMe } from '@/api/queries';
import type { Avatar } from '@/api/types';
import { ButtonLink } from '@/components/Button';
import { Search } from '@/components/Form';
import { Icon } from '@/components/Icon';
import { Empty, Fold, Page, Title, Waiting } from '@/components/Layout';
import { AvatarCard, AvatarCards } from './AvatarCard';
import styles from './Avatars.module.css';

function Group({ title, avatars, search, empty }: { title: string; avatars: Avatar[] | undefined; search: string; empty: ReactNode }) {
  const shown = avatars?.filter((a) => a.name.toLowerCase().includes(search))
    .sort((a, b) => b.updated_at.localeCompare(a.updated_at));
  return (
    <Fold title={title}>
      {!shown ? <Waiting /> : shown.length ? <AvatarCards>{shown.map((a) => <AvatarCard key={a.id} avatar={a} />)}</AvatarCards>
        : avatars?.length ? <p className="quiet">None of these match your search.</p> : empty}
    </Fold>
  );
}

export function AvatarsPage() {
  const me = useMe();
  const [text, setText] = useState('');
  const search = text.trim().toLowerCase();
  const { data: worn } = useQuery({ ...queries.avatar(me.currentAvatar), enabled: me.currentAvatar !== '', throwOnError: false });
  const { data: avatars } = useQuery(queries.avatars());
  const { data: mine } = useQuery(queries.avatars('mine'));
  const { data: favorites } = useQuery(queries.favorites('avatar'));
  return (
    <Page>
      <Title name="Current Avatar" light />
      <div className={styles.now}>
        {worn ? <AvatarCards><AvatarCard avatar={worn} /></AvatarCards> : <p className="quiet">You haven't picked one yet.</p>}
        <ButtonLink to="/upload"><Icon name="upload" />Upload an Avatar</ButtonLink>
      </div>
      <Search label="Search Avatars" value={text} onChange={setText} />
      <Group title="Favorite Avatars" search={search} avatars={favorites && avatars?.filter((a) => favorites.has(a.id))}
        empty={<Empty title="No favorites yet">Open an avatar and add it to your favorites. It shows up in the game too.</Empty>} />
      <Group title="My Avatars" search={search} avatars={mine?.filter((a) => a.authorId === me.id)}
        empty={<Empty title="You haven't uploaded an avatar">Send one from Unity with the Nebulaware package, or upload the .vrca file.</Empty>} />
      <Group title="Public Avatars" search={search} avatars={avatars?.filter((a) => a.releaseStatus === 'public')}
        empty={<Empty title="There are no public avatars yet">Upload one and make it public, and anyone can wear it.</Empty>} />
    </Page>
  );
}
