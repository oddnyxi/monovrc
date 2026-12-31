import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { api } from '@/api/client';
import { isStaff, queries, useAction, useMe } from '@/api/queries';
import { Button, Buttons } from '@/components/Button';
import { Confirm } from '@/components/Dialog';
import { Facts, Page, Panel, Prose, Section, Title, Waiting } from '@/components/Layout';
import { People, PersonRow, whereIs } from '@/components/Person';
import { count, day } from '@/lib/format';

export function GroupPage() {
  const { id = '' } = useParams();
  const me = useMe();
  const navigate = useNavigate();
  const { data: group } = useQuery(queries.group(id));
  const { data: members } = useQuery(queries.members(id));
  const refresh = [['group', id], ['members', id], ['groups'], ['groupsOf']];
  const membership = useAction((what: 'join' | 'leave') => api('POST', `/groups/${id}/${what}`), { refresh });
  const show = useAction((on: boolean) => api('PUT', `/groups/${id}/representation`, { body: { isRepresenting: on } }), {
    refresh: [['group']], done: 'Your nameplate changes in the next world you enter',
  });
  const remove = useAction(() => api('DELETE', `/groups/${id}`), {
    refresh: [['groups'], ['groupsOf']], done: 'Group deleted', onDone: () => void navigate('/groups'),
  });
  if (!group) return <Waiting />;
  const owner = group.ownerId === me.id;
  const member = group.membershipStatus === 'member';
  return (
    <Page>
      <Title name={group.name} light>{group.shortCode}</Title>
      <Panel title="About">
        {group.description && <Prose>{group.description}</Prose>}
        <Facts items={[
          ['group', 'Members', count(group.memberCount, 'person', 'people')],
          ['user', 'Started By', <Link key="owner" to={`/people/${group.ownerId}`}>{group.ownerDisplayName}</Link>],
          ['calendar', 'Since', day(group.createdAt)],
        ]} />
        <Buttons>
          {!member && <Button look="main" disabled={membership.isPending} onClick={() => { membership.mutate('join'); }}>Join Group</Button>}
          {member && <Button disabled={show.isPending} onClick={() => { show.mutate(!group.isRepresenting); }}>{group.isRepresenting ? 'Take off your nameplate' : 'Show on your nameplate'}</Button>}
          {member && !owner && <Button look="danger" disabled={membership.isPending} onClick={() => { membership.mutate('leave'); }}>Leave Group</Button>}
          {(owner || isStaff(me)) && <Confirm button="Delete Group" title={`Delete ${group.name}?`} text="Everyone in it loses the group." yes="Delete Group" onYes={() => { remove.mutate(); }} />}
        </Buttons>
      </Panel>
      <Section title="Members">{members ? <People>{members.map((u) => <PersonRow key={u.id} user={u} about={whereIs(u)} />)}</People> : <Waiting />}</Section>
    </Page>
  );
}
