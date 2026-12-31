import { useQuery } from '@tanstack/react-query';
import { queries } from '@/api/queries';
import { BRAND, Logo } from '@/components/Brand';
import { Buttons, ButtonLink } from '@/components/Button';
import { Note, Panel } from '@/components/Layout';
import { count } from '@/lib/format';
import styles from './Front.module.css';

export function FrontPage() {
  const { data: info } = useQuery({ ...queries.info, refetchInterval: 30_000, throwOnError: false });
  const { data: me } = useQuery(queries.me);
  const name = info?.name ?? BRAND;
  return (
    <main className={`${styles.gate} ${styles.wide}`}>
      <title>{name}</title>
      <div className={styles.hero}>
        <Logo size={96} />
        <h1>{name}</h1>
        <p>A private server for VRChat 2022.2.1. The game as it was, with your friends in it. Accounts, avatars and worlds live here, and everyone has VRC+.</p>
        <Buttons>
          {me ? <ButtonLink look="main" to="/">Go to the Site</ButtonLink> : (
            <>
              {info?.registration !== false && <ButtonLink look="main" to="/join">Create a New Account</ButtonLink>}
              <ButtonLink to="/signin">Login</ButtonLink>
            </>
          )}
        </Buttons>
      </div>
      {info && <Note><p>{info.players ? `${count(info.players, 'person is', 'people are')} playing right now.` : 'Nobody is playing right now. Be the first.'}</p></Note>}
      <div className={styles.steps}>
        <Panel title="1. Create an Account"><p>It belongs to this server only. A name and a password are enough.</p></Panel>
        <Panel title="2. Add the Client Mod"><p>Unzip <a href="/downloads/nebula-client.zip" download>the client mod</a> into your 2022.2.1 game folder.</p></Panel>
        <Panel title="3. Start the Game"><p>Sign in with the same name and password. Friends and invites work as they always did.</p></Panel>
      </div>
      <footer>Not affiliated with VRChat Inc. Free software under the GPL, version 3.</footer>
    </main>
  );
}
