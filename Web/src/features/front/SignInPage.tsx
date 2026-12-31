import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { Link, useLocation, useNavigate } from 'react-router';
import { api, basicAuth } from '@/api/client';
import { queries } from '@/api/queries';
import type { CurrentUser } from '@/api/types';
import { BRAND, Logo } from '@/components/Brand';
import { Button, ButtonLink } from '@/components/Button';
import { Form, Problem, TextField } from '@/components/Form';
import { Note, Title } from '@/components/Layout';
import styles from './Front.module.css';

function useEnter(enter: (name: string, password: string) => Promise<CurrentUser>) {
  const client = useQueryClient();
  const navigate = useNavigate();
  const { then = '/' } = (useLocation().state ?? {}) as { then?: string };
  return useMutation({
    mutationFn: (data: FormData) => enter(String(data.get('name')).trim(), String(data.get('password'))),
    onSuccess: (me) => {
      client.clear();
      client.setQueryData(queries.me.queryKey, me);
      void navigate(then, { replace: true });
    },
  });
}

function Gate({ children }: { children: ReactNode }) {
  return (
    <main className={styles.gate}>
      <Link className={styles.logo} to="/start"><Logo size={64} /></Link>
      {children}
      <footer>{BRAND} is a private server and not affiliated with VRChat Inc.</footer>
    </main>
  );
}

export function SignInPage() {
  const { data: info } = useQuery({ ...queries.info, throwOnError: false });
  const enter = useEnter((name, password) =>
    api<CurrentUser>('GET', '/auth/user', { headers: basicAuth(name, password) }));
  return (
    <Gate>
      <Title name="Login" side={info?.registration !== false && <Link to="/join">Create a New Account</Link>} />
      <Form onSubmit={enter.mutate}>
        <TextField inside label="Username" name="name" autoComplete="username" autoCapitalize="none" spellCheck={false} required autoFocus />
        <TextField inside label="Password" name="password" type="password" autoComplete="current-password" required />
        <Problem>{enter.error?.message}</Problem>
        <Button look="teal" wide type="submit" disabled={enter.isPending}>Login</Button>
      </Form>
      <Note title={`New to ${BRAND}?`}>
        <div className={styles.learn}>
          <p>You need an account from this server and the client mod for VRChat 2022.2.1. Your normal VRChat account doesn't work here, so don't type its password.</p>
          <ButtonLink look="main" wide to="/start">Learn More</ButtonLink>
        </div>
      </Note>
    </Gate>
  );
}

export function JoinPage() {
  const enter = useEnter((username, password) =>
    api<CurrentUser>('POST', '/auth/register', { body: { username, password } }));
  const [mismatch, setMismatch] = useState(false);
  const join = (data: FormData) => {
    const same = data.get('password') === data.get('again');
    setMismatch(!same);
    if (same) enter.mutate(data);
  };
  return (
    <Gate>
      <Title name="Create a New Account" side={<Link to="/signin">Login</Link>} />
      <Form onSubmit={join}>
        <TextField
          inside label="Desired Username" name="name" autoComplete="username" autoCapitalize="none" spellCheck={false}
          required minLength={3} maxLength={32} autoFocus
          hint="3 to 32 letters, digits, spaces, dots, dashes or underscores. Everyone sees it."
        />
        <TextField inside label="Password" name="password" type="password" autoComplete="new-password" required minLength={8} />
        <TextField inside label="Re-Enter Password" name="again" type="password" autoComplete="new-password" required minLength={8} />
        <Note title="Use a Password of Its Own">
          <p>At least 8 characters, and not the one from your VRChat account or any other site.</p>
        </Note>
        <Problem>{mismatch ? "The two passwords aren't the same." : enter.error?.message}</Problem>
        <Button look="teal" wide type="submit" disabled={enter.isPending}>Create Account</Button>
      </Form>
    </Gate>
  );
}
