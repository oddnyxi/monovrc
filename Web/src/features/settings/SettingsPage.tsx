import { useQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { api } from '@/api/client';
import { isAdmin, isStaff, queries, useAction, useMe } from '@/api/queries';
import type { DeviceKey } from '@/api/types';
import { Button, Buttons, ButtonLink } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Check, Form, SelectField, TextArea, TextField } from '@/components/Form';
import { Card, Page, Title, Waiting } from '@/components/Layout';
import { faceOf, Picture } from '@/components/Picture';
import { PictureInput } from '@/features/upload/PictureInput';
import { day } from '@/lib/format';
import { crop } from '@/lib/upload';
import styles from './Settings.module.css';
import { useLeave, useSignOut } from './useSignOut';

const ME = [queries.me.queryKey, ['person']];
const PICTURE = 512;

function Row({ name, about, children }: { name: ReactNode; about: string; children: ReactNode }) {
  return <li><span><b>{name}</b><small>{about}</small></span>{children}</li>;
}

function Profile() {
  const me = useMe();
  const save = useAction((data: FormData) => api('PUT', `/users/${me.id}`, {
    body: { ...Object.fromEntries(data), allowAvatarCopying: data.has('allowAvatarCopying') },
  }), { refresh: ME, done: 'Profile saved' });
  const setPicture = useAction(async (file: File) => api('PUT', '/nebula/picture', { raw: await crop(file, PICTURE, PICTURE) }), { refresh: ME, done: 'Picture changed' });
  const dropPicture = useAction(() => api('DELETE', '/nebula/picture'), { refresh: ME, done: 'Picture removed' });
  return (
    <Card title="Profile">
      <Buttons>
        <div className={styles.face}><Picture url={faceOf(me, true)} name={me.displayName} /></div>
        <PictureInput onPick={setPicture.mutate}>{me.userIcon ? 'Change Picture' : 'Add a Picture'}</PictureInput>
        {me.userIcon && <Button look="danger" onClick={() => { dropPicture.mutate(); }}>Remove Picture</Button>}
      </Buttons>
      <Form onSubmit={save.mutate}>
        <SelectField label="Status" name="status" defaultValue={me.status}>
          <option value="join me">Join me</option>
          <option value="active">Online</option>
          <option value="ask me">Ask me</option>
          <option value="busy">Do not disturb</option>
        </SelectField>
        <TextField label="Status text" name="statusDescription" defaultValue={me.statusDescription} maxLength={32} />
        <TextArea label="About you" name="bio" defaultValue={me.bio} maxLength={512} />
        <Check name="allowAvatarCopying" defaultChecked={me.allowAvatarCopying}>Others may clone my public avatars</Check>
        <Button look="main" type="submit" disabled={save.isPending}>Save Profile</Button>
      </Form>
    </Card>
  );
}

function Password() {
  const me = useMe();
  const change = useAction((data: FormData) => api('PUT', `/users/${me.id}`, { body: Object.fromEntries(data) }), {
    refresh: [queries.devices.queryKey], done: 'Password changed. Other devices were signed out',
  });
  return (
    <Card title="Change Password">
      <Form onSubmit={change.mutate}>
        <TextField label="Current password" name="currentPassword" type="password" autoComplete="current-password" required />
        <TextField label="New password" name="password" type="password" autoComplete="new-password" minLength={8} required hint="At least 8 characters. Every other device is signed out." />
        <Button look="main" type="submit" disabled={change.isPending}>Change Password</Button>
      </Form>
    </Card>
  );
}

function DeviceRow({ device }: { device: DeviceKey }) {
  const remove = useAction(() => api('DELETE', `/nebula/keys/${device.id}`), { refresh: [queries.devices.queryKey], done: `${device.name} has to sign in again` });
  return (
    <Row name={device.name} about={`Last used ${day(device.used)}`}>
      <Button onClick={() => { remove.mutate(); }}>Sign Out</Button>
    </Row>
  );
}

function Devices() {
  const { data } = useQuery(queries.devices);
  return (
    <Card title="Computers That Stay Signed In">
      {!data ? <Waiting /> : data.length ? <ul className={styles.list}>{data.map((d) => <DeviceRow key={d.id} device={d} />)}</ul>
        : <p>None. When you sign in with the client mod, that computer is listed here.</p>}
    </Card>
  );
}

function Staff() {
  const me = useMe();
  const { data: bans } = useQuery(queries.bans);
  const announce = useAction((data: FormData) => api('POST', '/nebula/staff', { body: { do: 'announce', text: data.get('text') } }), { refresh: [], done: 'Everyone was told' });
  const unban = useAction((user: string) => api('POST', '/nebula/staff', { body: { do: 'unban', user } }), { refresh: [queries.bans.queryKey], done: 'Ban lifted' });
  return (
    <Card title="Staff">
      {isAdmin(me) && (
        <Form onSubmit={announce.mutate}>
          <TextField label="Message to everyone in the game" name="text" maxLength={200} required />
          <Button look="main" type="submit" disabled={announce.isPending}>Send Message</Button>
        </Form>
      )}
      {bans && bans.length > 0 && (
        <ul className={styles.list}>{bans.map((b) => (
          <Row key={b.id} name={<Link to={`/people/${b.id}`}>{b.displayName}</Link>} about={`Banned by ${b.by} on ${day(b.at)}${b.reason && `: ${b.reason}`}`}>
            <Button onClick={() => { unban.mutate(b.id); }}>Lift Ban</Button>
          </Row>
        ))}</ul>
      )}
      {bans?.length === 0 && <p className="quiet">Nobody is banned.</p>}
    </Card>
  );
}

export function SettingsPage() {
  const me = useMe();
  const leave = useLeave();
  const signOut = useSignOut();
  const remove = useAction((password: string) => api('PUT', `/user/${me.id}/delete`, { body: { password } }), { refresh: [], onDone: leave });
  return (
    <Page>
      <Title name="Account Settings" />
      <Profile />
      <Password />
      <Devices />
      {isStaff(me) && <Staff />}
      <Card title="Account">
        <Buttons>
          <Button onClick={() => { signOut.mutate(); }}>Logout</Button>
          <ButtonLink to={`/people/${me.id}`}>See Your Page</ButtonLink>
          <Confirm button="Delete Account" title="Delete your account?" text="Your avatars, worlds, friends and groups go with it. This can't be undone." yes="Delete Everything" password onYes={(p) => { remove.mutate(p); }} />
        </Buttons>
      </Card>
    </Page>
  );
}
