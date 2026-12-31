import { useQuery } from '@tanstack/react-query';
import { useEffect, useState, type DragEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { api } from '@/api/client';
import { queries, useAction } from '@/api/queries';
import type { Avatar, UploadLimits, World } from '@/api/types';
import { Button } from '@/components/Button';
import { Check, Form, Problem, SelectField, TextField } from '@/components/Form';
import { Card, Columns, Empty, Page, Panel, Title, Waiting } from '@/components/Layout';
import { size } from '@/lib/format';
import { inspect, uploadFile, type Bundle } from '@/lib/upload';
import { contentBody, ContentFields } from './ContentFields';
import styles from './Upload.module.css';

interface Chosen extends Bundle {
  file: File;
}

function DropZone({ chosen, disabled, onFile }: { chosen: Chosen | undefined; disabled: boolean; onFile: (f: File) => void }) {
  const [over, setOver] = useState(false);
  const drag = (e: DragEvent) => {
    e.preventDefault();
    setOver(e.type === 'dragover');
    const file = e.type === 'drop' && e.dataTransfer.files[0];
    if (file && !disabled) onFile(file);
  };
  return (
    <label className={over ? `${styles.drop} ${styles.over}` : styles.drop} onDragOver={drag} onDragLeave={drag} onDrop={drag}>
      <input
        type="file" accept=".vrca,.vrcw" className="hidden" disabled={disabled}
        onChange={(e) => { const f = e.target.files?.[0]; if (f) onFile(f); }}
      />
      <strong>{chosen ? chosen.file.name : 'Choose a .vrca or .vrcw file'}</strong>
      <span className="quiet">
        {chosen ? `${chosen.kind === 'avatar' ? 'Avatar' : 'World'}, ${size(chosen.file.size)}, built with Unity ${chosen.unity}` : 'or drop it here'}
      </span>
    </label>
  );
}

function Progress({ done }: { done: number }) {
  return (
    <div className={styles.track} role="progressbar" aria-label="Uploading" aria-valuenow={Math.round(done * 100)}>
      <i className={styles.done} style={{ width: `${done * 100}%` }} />
    </div>
  );
}

function UploadForm({ limits, target }: { limits: UploadLimits; target: Avatar | World | undefined }) {
  const navigate = useNavigate();
  const [chosen, setChosen] = useState<Chosen>();
  const [problem, setProblem] = useState<string>();
  const [shot, setShot] = useState<Blob>();
  const [done, setDone] = useState(0);

  const upload = useAction(async (data: FormData) => {
    if (!chosen) throw new Error('Choose a file first.');
    const { kind, file, unity } = chosen;
    setDone(0);
    const platform = String(data.get('platform'));
    const about = target ? {} : await contentBody(kind, data, shot);
    const worldId = String(data.get('worldId') ?? '').trim();
    const extension = kind === 'avatar' ? '.vrca' : '.vrcw';
    const assetUrl = await uploadFile(file, `${file.name} ${platform}`, extension, setDone);
    const body = { ...about, ...(worldId && { id: worldId }), assetUrl, platform, unityVersion: unity };
    return api<Avatar | World>(target ? 'PUT' : 'POST', `/${kind}s${target ? `/${target.id}` : ''}`, { body });
  }, {
    done: (c) => `${c.name} is uploaded`,
    onDone: (c) => void navigate(`/${c.id.startsWith('avtr_') ? 'avatars' : 'worlds'}/${c.id}`),
  });

  useEffect(() => {
    if (!upload.isPending) return;
    const hold = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener('beforeunload', hold);
    return () => { window.removeEventListener('beforeunload', hold); };
  }, [upload.isPending]);

  const choose = async (file: File) => {
    try {
      const bundle = await inspect(file, limits);
      const wanted = target && (target.id.startsWith('avtr_') ? 'avatar' : 'world');
      if (wanted && bundle.kind !== wanted) throw new Error(`${target.name} is a${wanted === 'avatar' ? 'n avatar' : ' world'}, and this file isn't.`);
      setChosen({ ...bundle, file });
      setProblem(undefined);
    } catch (e) {
      setChosen(undefined);
      setProblem((e as Error).message);
    }
  };

  return (
    <Form onSubmit={upload.mutate}>
      <DropZone chosen={chosen} disabled={upload.isPending} onFile={(f) => void choose(f)} />
      <Problem>{problem ?? upload.error?.message}</Problem>
      {chosen && (
        <>
          {!target && (
            <ContentFields
              key={chosen.file.name} kind={chosen.kind} shot={shot} onShot={setShot}
              start={{ name: chosen.file.name.replace(/\.[^.]+$/, ''), description: '', isPublic: false, capacity: 16, imageUrl: '' }}
            />
          )}
          <SelectField label="Built for" name="platform">
            <option value="standalonewindows">PC</option>
            <option value="android">Quest</option>
          </SelectField>
          {chosen.kind === 'world' && !target && (
            <TextField label="World ID" name="worldId" placeholder="wrld_" spellCheck={false} hint="From the Pipeline Manager in Unity. Leave it empty to get a new one." />
          )}
          <Check name="rights" required>I made this, or I have permission to upload it</Check>
          {upload.isPending && <Progress done={done} />}
          <Button look="main" type="submit" disabled={upload.isPending}>
            {upload.isPending ? `Uploading, ${Math.round(done * 100)}%` : `Upload ${chosen.kind}`}
          </Button>
        </>
      )}
    </Form>
  );
}

export function UploadPage() {
  const [params] = useSearchParams();
  const id = params.get('for') ?? '';
  const { data: limits } = useQuery(queries.limits);
  const { data: avatar } = useQuery({ ...queries.avatar(id), enabled: id.startsWith('avtr_') });
  const { data: world } = useQuery({ ...queries.world(id), enabled: /^wr?ld_/.test(id) });
  const target = avatar ?? world;
  if (!limits || (id && !target)) return <Waiting />;
  if (!limits.allowed) return <Page><Title name="Upload" /><Empty title="Uploads are switched off">The server's owner can turn them on again.</Empty></Page>;
  return (
    <Page>
      <Title name={target ? `New Build of ${target.name}` : 'Upload'} />
      <Columns>
        <Card title={target ? 'Choose the File' : 'From a File'}>
          {!target && <p>New uploads are private until you make them public.</p>}
          <UploadForm limits={limits} target={target} />
        </Card>
        <Panel title="From Unity">
          <p>The Nebulaware package builds and uploads in one go, avatars and worlds, for PC and Quest. It works in a Unity {limits.unityVersion} project next to the VRChat SDK.</p>
          <p><a href="/downloads/nebulaware-uploader.unitypackage" download>Get the Unity package</a></p>
          <h3>Your Storage</h3>
          <p>{size(limits.usedBytes)} of {size(limits.maxBytes)} used. An avatar can be up to {size(limits.maxAvatarBytes)}, a world up to {size(limits.maxWorldBytes)}.</p>
        </Panel>
      </Columns>
    </Page>
  );
}
