import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { queries, useMe } from '@/api/queries';
import { ButtonLink } from '@/components/Button';
import { Empty, Page, Section, Title, Waiting } from '@/components/Layout';
import { FriendLocations } from '@/features/locations/Locations';
import { WorldRow } from '@/features/worlds/WorldRow';

const SHOWN = 6;

function RandomWorlds() {
  const { data: worlds } = useQuery(queries.worlds());
  const [seed] = useState(() => Math.random());
  if (!worlds) return <Waiting />;
  const start = Math.floor(seed * worlds.length);
  const picked = [...worlds.slice(start), ...worlds.slice(0, start)].slice(0, SHOWN);
  if (!picked.length) {
    return <Empty title="There are no worlds yet" action={<ButtonLink look="main" to="/upload">Upload a World</ButtonLink>}>Upload the first one, or ask the server's owner to import the ones that came with the game.</Empty>;
  }
  return <>{picked.map((w) => <WorldRow key={w.id} world={w} />)}</>;
}

export function HomePage() {
  const me = useMe();
  return (
    <Page>
      <Title name={`Greetings, ${me.displayName}!`} />
      <Section title="Friend Locations"><FriendLocations /></Section>
      <Section title="Ever Been to One of These?"><RandomWorlds /></Section>
    </Page>
  );
}
