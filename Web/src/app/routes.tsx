import { useQuery } from '@tanstack/react-query';
import type { ComponentType } from 'react';
import { Navigate, useLocation, type RouteObject } from 'react-router';
import { queries } from '@/api/queries';
import { AvatarPage } from '@/features/avatars/AvatarPage';
import { AvatarsPage } from '@/features/avatars/AvatarsPage';
import { DownloadPage } from '@/features/download/DownloadPage';
import { FrontPage } from '@/features/front/FrontPage';
import { JoinPage, SignInPage } from '@/features/front/SignInPage';
import { GroupPage } from '@/features/groups/GroupPage';
import { GroupsPage } from '@/features/groups/GroupsPage';
import { HomePage } from '@/features/home/HomePage';
import { InboxPage } from '@/features/inbox/InboxPage';
import { BlocksPage } from '@/features/people/BlocksPage';
import { LocationsPage } from '@/features/locations/Locations';
import { PersonPage } from '@/features/people/PersonPage';
import { SearchPage } from '@/features/search/SearchPage';
import { SettingsPage } from '@/features/settings/SettingsPage';
import { UploadPage } from '@/features/upload/UploadPage';
import { WorldPage } from '@/features/worlds/WorldPage';
import { MyWorldsPage, WorldsPage } from '@/features/worlds/WorldsPage';
import { NotFound, Problem } from './Problem';
import { Shell } from './Shell';

function Gate({ inside: Inside, outside: Outside }: { inside?: ComponentType; outside?: ComponentType }) {
  const { data: me, isPending, error } = useQuery(queries.me);
  const { pathname } = useLocation();
  if (isPending) return null;
  if (error) throw error;
  if (me) return Inside ? <Inside /> : <Navigate to="/" replace />;
  return Outside ? <Outside /> : <Navigate to="/signin" replace state={{ then: pathname }} />;
}

export const routes: RouteObject[] = [
  { path: '/signin', element: <Gate outside={SignInPage} />, errorElement: <Problem /> },
  { path: '/start', element: <FrontPage />, errorElement: <Problem /> },
  { path: '/join', element: <Gate outside={JoinPage} />, errorElement: <Problem /> },
  {
    element: <Gate inside={Shell} outside={SignInPage} />,
    path: '/',
    errorElement: <Problem />,
    children: [{ index: true, element: <HomePage /> }],
  },
  {
    element: <Gate inside={Shell} />,
    errorElement: <Problem />,
    children: [
      { path: '/worlds', element: <WorldsPage /> },
      { path: '/worlds/mine', element: <MyWorldsPage /> },
      { path: '/worlds/:id', element: <WorldPage /> },
      { path: '/avatars', element: <AvatarsPage /> },
      { path: '/avatars/:id', element: <AvatarPage /> },
      { path: '/people', element: <Navigate to="/search" replace /> },
      { path: '/people/:id', element: <PersonPage /> },
      { path: '/groups', element: <GroupsPage /> },
      { path: '/groups/:id', element: <GroupPage /> },
      { path: '/locations', element: <LocationsPage /> },
      { path: '/search/:query?', element: <SearchPage /> },
      { path: '/blocks', element: <BlocksPage /> },
      { path: '/download', element: <DownloadPage /> },
      { path: '/inbox', element: <InboxPage /> },
      { path: '/upload', element: <UploadPage /> },
      { path: '/settings', element: <SettingsPage /> },
      { path: '*', element: <NotFound /> },
    ],
  },
];
