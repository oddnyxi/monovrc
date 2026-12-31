import { useState } from 'react';
import { api } from '@/api/client';
import { useAction } from '@/api/queries';
import type { Avatar, World } from '@/api/types';
import { Button, Buttons } from '@/components/Button';
import { Dialog } from '@/components/Dialog';
import { Form } from '@/components/Form';
import type { Kind } from '@/lib/upload';
import { contentBody, ContentFields } from './ContentFields';

export function EditContent({ kind, content }: { kind: Kind; content: Avatar | World }) {
  const [open, setOpen] = useState(false);
  const [shot, setShot] = useState<Blob>();
  const close = () => { setOpen(false); setShot(undefined); };
  const save = useAction(
    async (data: FormData) => api('PUT', `/${kind}s/${content.id}`, { body: await contentBody(kind, data, shot) }),
    { refresh: [[kind], [`${kind}s`]], done: 'Changes saved', onDone: close },
  );
  return (
    <>
      <Button onClick={() => { setOpen(true); }}>Edit</Button>
      {open && (
        <Dialog title={`Edit ${content.name}`} onClose={close}>
          <Form onSubmit={save.mutate}>
            <ContentFields
              kind={kind} shot={shot} onShot={setShot}
              start={{
                name: content.name, description: content.description, isPublic: content.releaseStatus === 'public',
                capacity: 'capacity' in content ? content.capacity : 16, imageUrl: content.imageUrl,
              }}
            />
            <Buttons>
              <Button look="main" type="submit" disabled={save.isPending}>Save Changes</Button>
              <Button onClick={close}>Cancel</Button>
            </Buttons>
          </Form>
        </Dialog>
      )}
    </>
  );
}
