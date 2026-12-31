import { useRouteError } from 'react-router';
import { ApiError } from '@/api/client';
import { Button, Buttons, ButtonLink } from '@/components/Button';
import { Page, Title } from '@/components/Layout';

export function NotFound() {
  return (
    <Page>
      <Title name="Page Not Found" />
      <p>The link may be old, or what it led to was deleted or made private.</p>
      <Buttons><ButtonLink look="main" to="/">Go Home</ButtonLink></Buttons>
    </Page>
  );
}

export function Problem() {
  const error = useRouteError();
  if (error instanceof ApiError && error.status === 404) return <NotFound />;
  const text = error instanceof ApiError ? error.message : 'Something on this page failed. Loading it again usually helps.';
  return (
    <main style={{ maxWidth: '48rem', margin: '0 auto', padding: '2rem 1.25rem' }}>
      <Page>
        <Title name="This Page Couldn't Load" />
        <p>{text}</p>
        <Buttons>
          <Button look="main" onClick={() => { location.reload(); }}>Try Again</Button>
          <ButtonLink to="/">Go Home</ButtonLink>
        </Buttons>
      </Page>
    </main>
  );
}
