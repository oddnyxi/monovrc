import { useQuery } from '@tanstack/react-query';
import { useDeferredValue, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { api } from '@/api/client';
import { queries, useAction } from '@/api/queries';
import type { Group } from '@/api/types';
import { Button, Buttons } from '@/components/Button';
import { Dialog } from '@/components/Dialog';
import { Form, Search, TextArea, TextField } from '@/components/Form';
import { Badge, Empty, Page, Title, Waiting } from '@/components/Layout';
import { count } from '@/lib/format';
import styles from './Groups.module.css';

function StartGroup() {
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const close = () => { setOpen(false); };
  const start = useAction((data: FormData) => api<Group>('POST', '/groups', { body: Object.fromEntries(data) }), {
    refresh: [['groups'], ['groupsOf']], done: 'Group started', onDone: (g) => void navigate(`/groups/${g.id}`),
  });
  return (
    <>
      <Button look="main" onClick={() => { setOpen(true); }}>Start a Group</Button>
      {open && (
        <Dialog title="Start a Group" onClose={close}>
          <Form onSubmit={start.mutate}>
            <TextField label="Name" name="name" required minLength={3} maxLength={64} />
            <TextField label="Short code" name="shortCode" required pattern="[A-Za-z0-9]{3,6}" maxLength={6} hint="3 to 6 letters or digits. It's shown on nameplates." />
            <TextArea label="What it's about" name="description" maxLength={250} />
            <Buttons>
              <Button look="main" type="submit" disabled={start.isPending}>Start Group</Button>
              <Button onClick={close}>Cancel</Button>
            </Buttons>
          </Form>
        </Dialog>
      )}
    </>
  );
}

export function GroupsPage() {
  const [text, setText] = useState('');
  const search = useDeferredValue(text.trim());
  const { data } = useQuery({ ...queries.groups(search), placeholderData: (previous) => previous });
  return (
    <Page>
      <Title name="Groups" side={<StartGroup />} />
      <Search label="Name or Short Code" value={text} onChange={setText} />
      {!data ? <Waiting /> : data.length ? (
        <ul className={styles.list}>
          {data.map((g) => (
            <li key={g.id}>
              <h2><Link to={`/groups/${g.id}`}>{g.name}</Link> <Badge>{g.shortCode}</Badge></h2>
              <p>{g.description}</p>
              <small>{count(g.memberCount, 'member')}{g.membershipStatus === 'member' && ', including you'}</small>
            </li>
          ))}
        </ul>
      ) : search
        ? <Empty title={`No group matches “${search}”`}>Search by name, or by the short code.</Empty>
        : <Empty title="No groups yet">Start one for your friends. Anyone can join it.</Empty>}
    </Page>
  );
}
