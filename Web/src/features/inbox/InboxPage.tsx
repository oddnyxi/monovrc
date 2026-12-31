import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { api } from '@/api/client';
import { queries, useAction } from '@/api/queries';
import type { Notification } from '@/api/types';
import { Button, Buttons, ButtonLink, Choice } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Icon } from '@/components/Icon';
import { Empty, Page, Title, Waiting } from '@/components/Layout';
import { People, PersonRow, whereIs } from '@/components/Person';
import { moment } from '@/lib/format';
import { action, details, message } from '@/lib/notifications';
import styles from './Inbox.module.css';

const REFRESH = [queries.notifications.queryKey, queries.friends.queryKey, ['friendStatus']];

const SHOW = { all: 'All', requests: 'Friend Requests', invites: 'Invites', other: 'Other' };
type Show = keyof typeof SHOW;

const KIND: Record<Notification['type'], [name: string, group: Show]> = {
  friendRequest: ['Friend Request', 'requests'],
  invite: ['Invite', 'invites'],
  requestInvite: ['Invite Request', 'invites'],
  inviteResponse: ['Answer', 'other'],
  requestInviteResponse: ['Answer', 'other'],
};

function Message({ notification: n }: { notification: Notification }) {
  const { data: sender } = useQuery({ ...queries.person(n.senderUserId), throwOnError: false });
  const answer = useAction(
    (what: 'accept' | 'hide') => api('PUT', `/auth/user/notifications/${n.id}/${what}`), { refresh: REFRESH },
  );
  const request = n.type === 'friendRequest';
  const world = details(n).worldId?.split(':')[0];
  const text = message(n);
  return (
    <li className={styles.message}>
      <header>
        <button type="button" aria-label={`Dismiss, from ${n.senderUsername}`} disabled={answer.isPending} onClick={() => { answer.mutate('hide'); }}><Icon name="close" size={18} /></button>
        <h2><Icon name="mail" size={22} /><Link to={`/people/${n.senderUserId}`}>{n.senderUsername}</Link> <small>— <i>{KIND[n.type][0]}</i> — <time dateTime={n.created_at}>{moment(n.created_at)}</time></small></h2>
      </header>
      <div className={styles.body}>
        {sender && <People><PersonRow user={sender} about={<em>{whereIs(sender)}</em>} /></People>}
        <p>{action(n)}{text && `: “${text}”`}</p>
        <div className={styles.answers}>
          <Button disabled={answer.isPending} onClick={() => { answer.mutate('hide'); }}>{request ? 'Decline' : 'Dismiss'}</Button>
          {request && <Button look="main" disabled={answer.isPending} onClick={() => { answer.mutate('accept'); }}><Icon name="check" size={14} />Accept</Button>}
          {world && <ButtonLink look="main" to={`/worlds/${world}`}>See World</ButtonLink>}
        </div>
      </div>
    </li>
  );
}

export function InboxPage() {
  const [show, setShow] = useState<Show>('all');
  const { data: list } = useQuery(queries.notifications);
  const clear = useAction(() => api('PUT', '/auth/user/notifications/clear'), { refresh: REFRESH, done: 'Messages cleared' });
  const shown = list?.filter((n) => show === 'all' || KIND[n.type][1] === show);
  return (
    <Page>
      <Title name="Messages" light side={<Choice label="Show" options={SHOW} now={show} onChange={setShow} />} />
      {!shown ? <Waiting /> : shown.length ? (
        <>
          <div className={styles.clear}>
            <Buttons><Confirm button="Clear All Messages" title="Clear all messages?" text="Friend requests among them are declined." yes="Clear All" onYes={() => { clear.mutate(); }} /></Buttons>
          </div>
          <ul className={styles.list}>{shown.map((n) => <Message key={n.id} notification={n} />)}</ul>
        </>
      ) : <Empty title="Nothing is waiting for you">Friend requests and invites arrive here and in the game.</Empty>}
    </Page>
  );
}
