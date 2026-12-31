import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { queries, useMe } from '@/api/queries';
import { Empty, Page, Section, Title, Waiting } from '@/components/Layout';
import { People, PersonRow } from '@/components/Person';
import { AvatarCard, AvatarCards } from '@/features/avatars/AvatarCard';
import { WorldTiles } from '@/features/worlds/WorldsPage';
import { count } from '@/lib/format';

const SHOWN = 12;

export function SearchPage() {
  const me = useMe();
  const { query = '' } = useParams();
  const wanted = query.toLowerCase();
  const { data: people } = useQuery(queries.people(query));
  const { data: allWorlds } = useQuery(queries.worlds());
  const { data: allAvatars } = useQuery(queries.avatars());
  const { data: allGroups } = useQuery(queries.groups(query));
  if (!people || !allWorlds || !allAvatars || !allGroups) return <Waiting />;

  const users = people.filter((u) => u.id !== me.id)
    .sort((a, b) => Number(a.state === 'offline') - Number(b.state === 'offline') || a.displayName.localeCompare(b.displayName));
  const named = <T extends { name: string }>(list: T[]) => (wanted ? list.filter((x) => x.name.toLowerCase().includes(wanted)).slice(0, SHOWN) : []);
  const worlds = named(allWorlds);
  const avatars = named(allAvatars);
  const groups = wanted ? allGroups : [];
  return (
    <Page>
      <Title name={query ? `Search Results For “${query}”` : 'People'} />
      {users.length > 0 && <Section title="Users"><People>{users.map((u) => <PersonRow key={u.id} user={u} />)}</People></Section>}
      {worlds.length > 0 && <Section title="Worlds"><WorldTiles worlds={worlds} /></Section>}
      {avatars.length > 0 && <Section title="Avatars"><AvatarCards>{avatars.map((a) => <AvatarCard key={a.id} avatar={a} />)}</AvatarCards></Section>}
      {groups.length > 0 && (
        <Section title="Groups">
          <ul>{groups.map((g) => <li key={g.id}><Link to={`/groups/${g.id}`}>{g.name}</Link> <span className="quiet">{g.shortCode}, {count(g.memberCount, 'member')}</span></li>)}</ul>
        </Section>
      )}
      {!users.length && !worlds.length && !avatars.length && !groups.length && (query
        ? <Empty title="Nothing found">Any part of a name works, so try a shorter piece.</Empty>
        : <Empty title="You're the first one here">Tell your friends where to find you.</Empty>)}
    </Page>
  );
}
