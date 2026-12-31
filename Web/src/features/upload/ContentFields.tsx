import { useEffect, useMemo } from 'react';
import { Check, TextArea, TextField } from '@/components/Form';
import { Picture } from '@/components/Picture';
import { useToast } from '@/components/Toasts';
import { crop, uploadFile, type Kind } from '@/lib/upload';
import { PictureInput } from './PictureInput';
import styles from './Upload.module.css';

export interface ContentValues {
  name: string;
  description: string;
  isPublic: boolean;
  capacity: number;
  imageUrl: string;
}

interface Props {
  kind: Kind;
  start: ContentValues;
  shot: Blob | undefined;
  onShot: (shot: Blob) => void;
}

export function ContentFields({ kind, start, shot, onShot }: Props) {
  const toast = useToast();
  const preview = useMemo(() => shot && URL.createObjectURL(shot), [shot]);
  useEffect(() => () => { if (preview) URL.revokeObjectURL(preview); }, [preview]);
  const pick = (file: File) => {
    crop(file, 1200, 900).then(onShot, (e: unknown) => { toast((e as Error).message, 'bad'); });
  };
  return (
    <>
      <TextField label="Name" name="name" defaultValue={start.name} maxLength={64} required />
      <TextArea label="Description" name="description" defaultValue={start.description} maxLength={2000} />
      <div className={styles.shot}>
        {preview ? <img src={preview} alt="The new picture" /> : <Picture url={start.imageUrl} name={start.name} />}
      </div>
      <PictureInput onPick={pick}>{shot ?? start.imageUrl ? 'Change Picture' : 'Add a Picture'}</PictureInput>
      {kind === 'world' && <TextField label="Room for how many people" name="capacity" type="number" min={1} max={80} defaultValue={start.capacity} />}
      <Check name="public" defaultChecked={start.isPublic}>{kind === 'world' ? 'Show it in the world list for everyone' : 'Let anyone wear it'}</Check>
    </>
  );
}

export async function contentBody(kind: Kind, data: FormData, shot: Blob | undefined) {
  const name = String(data.get('name')).trim();
  return {
    name,
    description: String(data.get('description')),
    releaseStatus: data.has('public') ? 'public' : 'private',
    ...(kind === 'world' && { capacity: Number(data.get('capacity')) }),
    ...(shot && { imageUrl: await uploadFile(shot, `${name} picture`, '.jpg') }),
  };
}
