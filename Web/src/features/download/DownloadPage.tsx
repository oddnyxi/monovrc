import { useQuery } from '@tanstack/react-query';
import { queries } from '@/api/queries';
import { BRAND } from '@/components/Brand';
import { Buttons, ButtonLink, Download } from '@/components/Button';
import { Card, Page, Title } from '@/components/Layout';
import { size } from '@/lib/format';
import styles from './Download.module.css';

export function DownloadPage() {
  const { data: limits } = useQuery({ ...queries.limits, throwOnError: false });
  return (
    <Page>
      <div className={styles.center}>
        <Title name={`Download ${BRAND}`} />
        <Buttons>
          <Download look="main" href="/downloads/nebula-client.zip">Client Mod</Download>
          <Download look="main" href="/downloads/nebulaware-uploader.unitypackage">Unity Package</Download>
        </Buttons>
        <p>The client mod connects your own copy of VRChat 2022.2.1 to this server. Unzip it into the game's folder, start the game, and sign in with the same name and password as here.</p>
      </div>
      <div className={styles.pair}>
        <Card title="Worlds">
          <p>Build a world with the VRChat SDK and send it here straight from Unity.{limits && ` It can be up to ${size(limits.maxWorldBytes)}.`}</p>
          <ButtonLink look="main" to="/upload">Upload a World</ButtonLink>
        </Card>
        <Card title="Avatars">
          <p>The same package uploads avatars, for PC and Quest.{limits && ` One can be up to ${size(limits.maxAvatarBytes)}.`}</p>
          <ButtonLink look="main" to="/upload">Upload an Avatar</ButtonLink>
        </Card>
      </div>
      {limits && <p className={styles.center}>The package works in a Unity {limits.unityVersion} project next to the VRChat SDK.</p>}
    </Page>
  );
}
