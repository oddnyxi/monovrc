import { useQuery } from '@tanstack/react-query';
import { Fragment } from 'react';
import { Link, useParams } from 'react-router';
import { api } from '@/api/client';
import { isStaff, queries, useAction, useMe } from '@/api/queries';
import type { User } from '@/api/types';
import { Button, ButtonLink, Stack } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Icon } from '@/components/Icon';
import { Facts, Page, Prose, Section, Title, Waiting } from '@/components/Layout';
import { Dot, whereIs, Whereabouts } from '@/components/Person';
import { faceOf, Picture } from '@/components/Picture';
import { AvatarCard, AvatarCards } from '@/features/avatars/AvatarCard';
import { InviteMe } from '@/features/worlds/InviteMe';
import { WorldTiles } from '@/features/worlds/WorldsPage';
import { day, rankOf, worldOf } from '@/lib/format';
import styles from './Person.module.css';

const RANKS = { visitor: 'Visitor', new: 'New User', user: 'User', known: 'Known User', trusted: 'Trusted User' };

function FriendButtons({ user }: { user: User }) {
  const me = useMe();
  const { data: status } = useQuery(queries.friendStatus(user.id));
  const { data: self } = useQuery(queries.person(me.id));
  const { data: notifications } = useQuery(queries.notifications);
  const refresh = [['friendStatus', user.id], ['person', user.id], queries.friends.queryKey, queries.notifications.queryKey];
  const request = notifications?.find((n) => n.type === 'friendRequest' && n.senderUserId === user.id);

  const add = useAction(() => api('POST', `/user/${user.id}/friendRequest`), { refresh, done: 'Friend request sent' });
  const cancel = useAction(() => api('DELETE', `/user/${user.id}/friendRequest`), { refresh, done: 'Friend request cancelled' });
  const accept = useAction(() => api('PUT', `/auth/user/notifications/${request?.id ?? ''}/accept`), { refresh });
  const remove = useAction(() => api('DELETE', `/auth/user/friends/${user.id}`), { refresh, done: `${user.displayName} is no longer your friend` });
  const invite = useAction(() => api('POST', `/invite/${user.id}`, { body: { instanceId: self?.location } }), { refresh: [], done: 'Invite sent' });
  const ask = useAction(() => api('POST', `/requestInvite/${user.id}`, { body: {} }), { refresh: [], done: 'Asked for an invite' });

  if (!status) return null;
  if (!status.isFriend) {
    if (request) return <Button look="main" disabled={accept.isPending} onClick={() => { accept.mutate(); }}><Icon name="check" size={20} />Accept</Button>;
    if (status.outgoingRequest) return <Button disabled={cancel.isPending} onClick={() => { cancel.mutate(); }}><Icon name="close" size={20} />Cancel Request</Button>;
    return <Button look="main" disabled={add.isPending} onClick={() => { add.mutate(); }}><Icon name="star" size={20} />Add Friend</Button>;
  }
  return (
    <>
      {user.state === 'online' && self && worldOf(self) && <Button look="main" disabled={invite.isPending} onClick={() => { invite.mutate(); }}><Icon name="ticket" size={20} />Invite Here</Button>}
      {user.state === 'online' && <Button disabled={ask.isPending} onClick={() => { ask.mutate(); }}><Icon name="mail" size={20} />Ask to Join</Button>}
      <Confirm button={<><Icon name="close" size={20} />Unfriend</>} title={`Remove ${user.displayName}?`} text="To be friends again, one of you has to send a new request." yes="Remove Friend" onYes={() => { remove.mutate(); }} />
    </>
  );
}

function ModerationButtons({ user }: { user: User }) {
  const { data } = useQuery(queries.moderations);
  const has = (type: string) => data?.some((m) => m.targetUserId === user.id && m.type === type) ?? false;
  const toggle = useAction(
    (type: 'mute' | 'block') => (has(type)
      ? api('PUT', '/auth/user/unplayermoderate', { body: { moderated: user.id, type } })
      : api('POST', '/auth/user/playermoderations', { body: { moderated: user.id, type } })),
    { refresh: [queries.moderations.queryKey] },
  );
  return (
    <>
      <Button disabled={toggle.isPending} onClick={() => { toggle.mutate('mute'); }}><Icon name={has('mute') ? 'mute' : 'mic'} size={20} />{has('mute') ? 'Unmute' : 'Mute'}</Button>
      <Button disabled={toggle.isPending} onClick={() => { toggle.mutate('block'); }}><Icon name="shield" size={20} />{has('block') ? 'Unblock' : 'Block'}</Button>
    </>
  );
}

function StaffButtons({ user }: { user: User }) {
  const { data: bans } = useQuery(queries.bans);
  const act = useAction((what: 'ban' | 'unban') => api('POST', '/nebula/staff', { body: { do: what, user: user.id } }), {
    refresh: [queries.bans.queryKey, ['person', user.id]],
    done: (r) => (r as { success: { message: string } }).success.message,
  });
  if (!bans) return null;
  if (bans.some((b) => b.id === user.id)) return <Button onClick={() => { act.mutate('unban'); }}><Icon name="lock" size={20} />Lift Ban</Button>;
  return <Confirm button={<><Icon name="lock" size={20} />Ban</>} title={`Ban ${user.displayName}?`} text="They leave the game within seconds and can't sign in until you lift it." yes="Ban" onYes={() => { act.mutate('ban'); }} />;
}

const links = (user: User) => user.bioLinks.filter((l) => /^https?:\/\//i.test(l) && URL.canParse(l));

export function PersonPage() {
  const { id = '' } = useParams();
  const me = useMe();
  const { data: user } = useQuery(queries.person(id));
  const { data: groups } = useQuery(queries.groupsOf(id));
  const { data: avatars } = useQuery(queries.avatarsOf(id));
  const { data: worlds } = useQuery(queries.worlds());
  if (!user) return <Waiting />;
  const made = worlds?.filter((w) => w.authorId === id) ?? [];
  const self = id === me.id;
  const rank = rankOf(user.tags);
  return (
    <Page>
      <Title name={user.displayName} light>{RANKS[rank]}</Title>
      <div className={styles.top}>
        <div className={styles.card} data-rank={rank}>
          <div className={styles.face} data-friend={user.isFriend || self}><Picture url={faceOf(user, true)} name={user.displayName} /></div>
          <div className={styles.about}>
            <p className={styles.name}><Dot user={user} />{user.displayName}</p>
            <p><em>{whereIs(user)}</em></p>
            {user.statusDescription && <p>{user.statusDescription}</p>}
            {user.bio && <Prose>{user.bio}</Prose>}
            {links(user).length > 0 && (
              <ul className={styles.links}>{links(user).map((l) => <li key={l}><a href={l} target="_blank" rel="noopener noreferrer nofollow"><Icon name="link" />{new URL(l).host}</a></li>)}</ul>
            )}
          </div>
          <div className={styles.facts}>
            <Facts items={[
              ['calendar', 'Joined', day(user.date_joined)],
              ['group', 'Groups', groups?.length ? groups.map((g, i) => <Fragment key={g.id}>{i > 0 && ', '}<Link to={`/groups/${g.id}`}>{g.name}</Link></Fragment>) : undefined],
              ['key', 'User ID', <span className="code" key="id">{user.id}</span>],
            ]} />
          </div>
          <Whereabouts user={user}>{!self && <InviteMe location={() => user.location} small />}</Whereabouts>
        </div>
        <Stack>
          {self ? <ButtonLink look="main" to="/settings"><Icon name="pencil" size={20} />Edit Profile</ButtonLink> : (
            <>
              <FriendButtons user={user} />
              <ModerationButtons user={user} />
              {isStaff(me) && <StaffButtons user={user} />}
            </>
          )}
        </Stack>
      </div>
      {made.length > 0 && <Section title={`${user.displayName}'s Worlds`} bold><WorldTiles worlds={made} /></Section>}
      {avatars && avatars.length > 0 && <Section title={`${user.displayName}'s Avatars`} bold><AvatarCards>{avatars.map((a) => <AvatarCard key={a.id} avatar={a} />)}</AvatarCards></Section>}
    </Page>
  );
}
