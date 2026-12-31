import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { createBrowserRouter, RouterProvider } from 'react-router';
import { ApiError } from '@/api/client';
import { Toasts } from '@/components/Toasts';
import { routes } from './routes';

const client = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      throwOnError: (_, query) => query.state.data === undefined,
      retry: (tries, e) => tries < 2 && !(e instanceof ApiError && e.status >= 400 && e.status < 500),
    },
  },
});
const router = createBrowserRouter(routes);

export function App() {
  return (
    <QueryClientProvider client={client}>
      <Toasts><RouterProvider router={router} /></Toasts>
    </QueryClientProvider>
  );
}
