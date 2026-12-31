import { useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '@/api/client';
import { queries, useAction } from '@/api/queries';

export function useLeave() {
  const client = useQueryClient();
  const navigate = useNavigate();
  return () => {
    client.clear();
    client.setQueryData(queries.me.queryKey, null);
    void navigate('/');
  };
}

export function useSignOut() {
  return useAction(() => api('PUT', '/logout'), { refresh: [], onDone: useLeave() });
}
