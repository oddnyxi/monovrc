import { useQuery } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { queries, useFavorite, useMe } from '@/api/queries';
import type { World } from '@/api/types';
import { Button, ButtonLink } from '@/components/Button';
import { Search } from '@/components/Form';
import { Icon } from '@/components/Icon';
import { Empty, Page, Section, Title, Waiting, type Fact } from '@/components/Layout';
import { Shelf, ShelfCard, Tile, Tiles } from '@/components/Tiles';
import tiles from '@/components/Tiles.module.css';
import { shortDay } from '@/lib/format';
import styles from './Worlds.module.css';

const ON_A_SHELF = 20;
const UPLOAD = <ButtonLink look="main" to="/upload">Upload a World</ButtonLink>;

const factsOf = (w: World): Fact[] => [
  ['user', 'Players', w.occupants],
  ['star', 'Favorites', w.favorites.toLocaleString()],
  ['group', 'Capacity', w.capacity],
  ['cloud', 'Updated', shortDay(w.updated_at)],
];

export const WorldTiles = ({ worlds }: { worlds: World[] }) => (
  <Tiles>{worlds.map((w) => <Tile key={w.id} to={`/worlds/${w.id}`} url={w.thumbnailImageUrl} name={w.name} builds={w.unityPackages} facts={factsOf(w)} />)}</Tiles>
);

function Unfavorite({ world }: { world: World }) {
  const { toggle } = useFavorite('world', world.id);
  return (
    <button type="button" className={tiles.corner} disabled={toggle.isPending} aria-label={`Remove ${world.name} from favorites`} onClick={() => { toggle.mutate(); }}>
      <Icon name="trash" size={16} />
    </button>
  );
}

function WorldShelf({ title, worlds, corner }: { title: string; worlds: World[]; corner?: (w: World) => ReactNode }) {
  if (!worlds.length) return null;
  return (
    <Section title={title} bold>
      <Shelf label={title}>
        {worlds.slice(0, ON_A_SHELF).map((w) => (
          <ShelfCard key={w.id} to={`/worlds/${w.id}`} url={w.thumbnailImageUrl} name={w.name} people={w.occupants} builds={w.unityPackages} about={`by ${w.authorName}`} corner={corner?.(w)} />
        ))}
      </Shelf>
    </Section>
  );
}

export function WorldsPage() {
  const { data: worlds } = useQuery(queries.worlds());
  const { data: favorites } = useQuery(queries.favorites('world'));
  if (!worlds) return <Waiting />;
  const newest = worlds.toSorted((a, b) => b.publicationDate.localeCompare(a.publicationDate));
  return (
    <Page>
      <WorldShelf title="Favorites" worlds={worlds.filter((w) => favorites?.has(w.id))} corner={(w) => <Unfavorite world={w} />} />
      <WorldShelf title="Active Now" worlds={worlds.filter((w) => w.occupants > 0).sort((a, b) => b.occupants - a.occupants)} />
      <WorldShelf title="New Worlds" worlds={newest} />
      <Title name="All Worlds" side={UPLOAD} />
      {worlds.length
        ? <WorldTiles worlds={worlds.toSorted((a, b) => a.name.localeCompare(b.name))} />
        : <Empty title="There are no worlds yet">Upload the first one, or ask the server's owner to import the ones that came with the game.</Empty>}
    </Page>
  );
}

const SORTS = { created_at: 'Creation Date', updated_at: 'Last Updated', name: 'Name', occupants: 'Players', favorites: 'Favorites' } as const;
type Sort = keyof typeof SORTS;

const compare = (by: Sort) => (a: World, b: World) => {
  const [x, y] = [a[by], b[by]];
  return typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y));
};

export function MyWorldsPage() {
  const me = useMe();
  const { data } = useQuery(queries.worlds('mine'));
  const [search, setSearch] = useState('');
  const [sort, setSort] = useState<Sort>('created_at');
  const [falling, setFalling] = useState(true);
  const [publicFirst, setPublicFirst] = useState(false);
  if (!data) return <Waiting />;
  const mine = data.filter((w) => w.authorId === me.id);
  const wanted = search.trim().toLowerCase();
  const open = (w: World) => Number(w.releaseStatus === 'public');
  const by = compare(sort);
  const shown = mine.filter((w) => w.name.toLowerCase().includes(wanted))
    .sort((a, b) => (publicFirst ? open(b) - open(a) : 0) || (falling ? by(b, a) : by(a, b)));
  return (
    <Page>
      <Title name="My Worlds" side={UPLOAD} />
      <div className={styles.tools}>
        <Search label="Search Your Worlds" value={search} onChange={setSearch} />
        <label><span>Sorting</span>
          <select value={sort} onChange={(e) => { setSort(e.target.value as Sort); }}>
            {Object.entries(SORTS).map(([id, name]) => <option key={id} value={id}>{name}</option>)}
          </select>
        </label>
        <label><span>Order</span>
          <select value={falling ? 'down' : 'up'} onChange={(e) => { setFalling(e.target.value === 'down'); }}>
            <option value="down">{sort === 'name' ? 'Z to A' : 'Highest First'}</option>
            <option value="up">{sort === 'name' ? 'A to Z' : 'Lowest First'}</option>
          </select>
        </label>
        <Button look="teal" aria-pressed={publicFirst} onClick={() => { setPublicFirst(!publicFirst); }}>Public First{publicFirst && <Icon name="check" size={14} />}</Button>
      </div>
      {shown.length ? <WorldTiles worlds={shown} />
        : mine.length ? <Empty title={`No world of yours is called “${search.trim()}”`}>Check the spelling, or clear the search.</Empty>
        : <Empty title="You haven't uploaded a world">Build one in Unity and send it here with the Nebulaware package, or upload the .vrcw file.</Empty>}
    </Page>
  );
}
