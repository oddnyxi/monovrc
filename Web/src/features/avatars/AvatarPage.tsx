import { useQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router';
import { api } from '@/api/client';
import { isAdmin, isStaff, queries, useAction, useFavorite, useMe } from '@/api/queries';
import { Button, Buttons, ButtonLink } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Icon } from '@/components/Icon';
import { Facts, Page, Panel, Title, Waiting } from '@/components/Layout';
import { EditContent } from '@/features/upload/EditContent';
import { day, PLATFORM } from '@/lib/format';
import { AvatarCard, AvatarCards } from './AvatarCard';

export function AvatarPage() {
  const { id = '' } = useParams();
  const me = useMe();
  const navigate = useNavigate();
  const { data: avatar } = useQuery(queries.avatar(id));
  const { isFavorite, toggle } = useFavorite('avatar', id);
  const wear = useAction(() => api('PUT', `/avatars/${id}/select`), { refresh: [['me']], done: () => `You wear ${avatar?.name ?? 'it'} now` });
  const remove = useAction(() => api('DELETE', `/avatars/${id}`), {
    refresh: [['avatars'], ['me']], done: 'Avatar deleted', onDone: () => void navigate('/avatars'),
  });
  if (!avatar) return <Waiting />;
  const mine = avatar.authorId === me.id;
  const worn = me.currentAvatar === avatar.id;
  return (
    <Page>
      <Title name={avatar.name} light />
      <AvatarCards>
        <AvatarCard avatar={avatar} big>
          <Buttons>
            {!avatar.pendingUpload && <Button look="main" disabled={worn || wear.isPending} onClick={() => { wear.mutate(); }}>{worn ? 'You Wear This' : 'Wear'}</Button>}
            <Button disabled={toggle.isPending} onClick={() => { toggle.mutate(); }}><Icon name="star" />{isFavorite ? 'Favorited' : 'Favorite'}</Button>
            {(mine || isAdmin(me)) && <EditContent kind="avatar" content={avatar} />}
            {mine && <ButtonLink to={`/upload?for=${avatar.id}`}><Icon name="upload" />New Build</ButtonLink>}
            {(mine || isStaff(me)) && <Confirm button="Delete" title={`Delete ${avatar.name}?`} text="Whoever wears it changes to the default avatar." yes="Delete Avatar" onYes={() => { remove.mutate(); }} />}
          </Buttons>
        </AvatarCard>
      </AvatarCards>
      <Panel title="Details">
        <Facts items={[
          ['globe', 'Works On', avatar.unityPackages.map((p) => PLATFORM[p.platform]).join(', ')],
          ['calendar', 'Created', day(avatar.created_at)],
          ['cloud', 'Updated', day(avatar.updated_at)],
          ['info', 'Version', avatar.version],
          ['key', 'Avatar ID', <span className="code" key="id">{avatar.id}</span>],
        ]} />
      </Panel>
    </Page>
  );
}
