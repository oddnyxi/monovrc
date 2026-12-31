import { queryOptions, useMutation, useQuery, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { useToast } from '@/components/Toasts';
import { api, ApiError, get, getAll } from './client';
import type {
  Avatar, Ban, CurrentUser, DeviceKey, Favorite, FriendStatus, Group, Id, Instance, Moderation,
  Notification, ServerInfo, UploadLimits, User, World, WorldDetails,
} from './types';

const live = { meta: { live: true } };

export const queries = {
  info: queryOptions({ queryKey: ['info'], queryFn: () => get<ServerInfo>('/nebula/info') }),
  me: queryOptions({
    queryKey: ['me'],
    queryFn: async () => {
      try {
        return await get<CurrentUser>('/auth/user');
      } catch (e) {
        if (e instanceof ApiError && e.status === 401) return null;
        throw e;
      }
    },
    staleTime: Infinity,
  }),
  friends: queryOptions({
    queryKey: ['friends'],
    queryFn: async () => {
      const [playing, others] = await Promise.all([
        getAll<User>('/auth/user/friends?offline=false'),
        getAll<User>('/auth/user/friends?offline=true'),
      ]);
      const order = { online: 0, active: 1, offline: 2 };
      return [...playing, ...others].sort(
        (a, b) => order[a.state] - order[b.state] || a.displayName.localeCompare(b.displayName),
      );
    },
    ...live,
  }),
  notifications: queryOptions({
    queryKey: ['notifications'],
    queryFn: async () => {
      const list = await getAll<Notification>('/auth/user/notifications');
      return list.sort((a, b) => b.created_at.localeCompare(a.created_at));
    },
    ...live,
  }),
  worlds: (filter: 'all' | 'mine' = 'all') =>
    queryOptions({
      queryKey: ['worlds', filter],
      queryFn: () => getAll<World>(filter === 'mine' ? '/worlds?user=me' : '/worlds'),
      ...live,
    }),
  world: (id: Id) =>
    queryOptions({ queryKey: ['world', id], queryFn: () => get<WorldDetails>(`/worlds/${id}`), ...live }),
  instances: (id: Id) =>
    queryOptions({
      queryKey: ['instances', id],
      queryFn: async () => {
        const { instances } = await get<WorldDetails>(`/worlds/${id}`);
        return Promise.all(
          instances.map(([instance]) => get<Instance>(`/worlds/${id}/${encodeURIComponent(instance)}`)),
        );
      },
      ...live,
    }),
  avatars: (filter: 'all' | 'mine' = 'all') =>
    queryOptions({
      queryKey: ['avatars', filter],
      queryFn: () => getAll<Avatar>(filter === 'mine' ? '/avatars?user=me' : '/avatars'),
    }),
  avatar: (id: Id) => queryOptions({ queryKey: ['avatar', id], queryFn: () => get<Avatar>(`/avatars/${id}`) }),
  favorites: (type: 'world' | 'avatar') =>
    queryOptions({
      queryKey: ['favorites', type],
      queryFn: async () => {
        const list = await getAll<Favorite>(`/favorites?type=${type}`);
        return new Map(list.map((f) => [f.favoriteId, f.id]));
      },
    }),
  people: (search: string) =>
    queryOptions({
      queryKey: ['people', search],
      queryFn: () => get<User[]>(`/users?n=100&search=${encodeURIComponent(search)}`),
    }),
  person: (id: Id) => queryOptions({ queryKey: ['person', id], queryFn: () => get<User>(`/users/${id}`), ...live }),
  friendStatus: (id: Id) =>
    queryOptions({
      queryKey: ['friendStatus', id],
      queryFn: () => get<FriendStatus>(`/user/${id}/friendStatus`),
      ...live,
    }),
  moderations: queryOptions({
    queryKey: ['moderations'],
    queryFn: () => get<Moderation[]>('/auth/user/playermoderations'),
  }),
  bans: queryOptions({ queryKey: ['bans'], queryFn: () => get<Ban[]>('/nebula/bans') }),
  groups: (search: string) =>
    queryOptions({
      queryKey: ['groups', search],
      queryFn: () => get<Group[]>(`/groups?n=100&query=${encodeURIComponent(search)}`),
    }),
  group: (id: Id) => queryOptions({ queryKey: ['group', id], queryFn: () => get<Group>(`/groups/${id}`) }),
  members: (id: Id) =>
    queryOptions({ queryKey: ['members', id], queryFn: () => getAll<User>(`/groups/${id}/members`) }),
  groupsOf: (id: Id) =>
    queryOptions({ queryKey: ['groupsOf', id], queryFn: () => get<Group[]>(`/users/${id}/groups`) }),
  avatarsOf: (id: Id) =>
    queryOptions({ queryKey: ['avatarsOf', id], queryFn: () => getAll<Avatar>(`/avatars?userId=${id}`) }),
  devices: queryOptions({ queryKey: ['devices'], queryFn: () => get<DeviceKey[]>('/nebula/keys') }),
  limits: queryOptions({ queryKey: ['limits'], queryFn: () => get<UploadLimits>('/files/usage') }),
};

export function useMe(): CurrentUser {
  const { data } = useQuery(queries.me);
  if (!data) throw new Error('useMe needs somebody signed in');
  return data;
}

export const isStaff = (u: User) => u.developerType !== 'none';
export const isAdmin = (u: User) => u.developerType === 'internal';

interface ActionOptions<T> {
  refresh?: QueryKey[];
  done?: string | ((result: T) => string);
  onDone?: (result: T) => void;
}

export function useAction<T, V = void>(run: (value: V) => Promise<T>, options: ActionOptions<T> = {}) {
  const client = useQueryClient();
  const toast = useToast();
  return useMutation({
    mutationFn: run,
    onSuccess: async (result) => {
      if (options.done) toast(typeof options.done === 'string' ? options.done : options.done(result));
      options.onDone?.(result);
      await Promise.all(
        options.refresh
          ? options.refresh.map((queryKey) => client.invalidateQueries({ queryKey }))
          : [client.invalidateQueries()],
      );
    },
    onError: (e) => toast(e.message, 'bad'),
  });
}

export function useFavorite(type: 'world' | 'avatar', id: Id) {
  const { data } = useQuery(queries.favorites(type));
  const favorite = data?.get(id);
  const toggle = useAction(
    () =>
      favorite
        ? api('DELETE', `/favorites/${favorite}`)
        : api('POST', '/favorites', { body: { type, favoriteId: id, tags: [`${type}s1`] } }),
    { refresh: [['favorites', type]] },
  );
  return { isFavorite: favorite !== undefined, toggle };
}
