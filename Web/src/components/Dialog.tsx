import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Button, Buttons } from './Button';
import { Form, TextField } from './Form';
import styles from './Dialog.module.css';

export function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => { ref.current?.showModal(); }, []);
  return <dialog ref={ref} className={styles.dialog} aria-label={title} onClose={onClose}><h2>{title}</h2>{children}</dialog>;
}

interface ConfirmProps {
  button: ReactNode;
  title: string;
  text: string;
  yes: string;
  password?: boolean;
  small?: boolean;
  onYes: (password: string) => void;
}

export function Confirm({ button, title, text, yes, password = false, small, onYes }: ConfirmProps) {
  const [open, setOpen] = useState(false);
  const close = () => { setOpen(false); };
  const submit = (data: FormData) => {
    close();
    onYes(String(data.get('password') ?? ''));
  };
  return (
    <>
      <Button look="danger" small={small} onClick={() => { setOpen(true); }}>{button}</Button>
      {open && (
        <Dialog title={title} onClose={close}>
          <Form onSubmit={submit}>
            <p className={styles.text}>{text}</p>
            {password && <TextField label="Your password" name="password" type="password" autoComplete="current-password" required />}
            <Buttons>
              <Button look="main" type="submit">{yes}</Button>
              <Button onClick={close}>Cancel</Button>
            </Buttons>
          </Form>
        </Dialog>
      )}
    </>
  );
}
