import { useId, type FormEvent, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react';
import { Icon } from './Icon';
import styles from './Form.module.css';

export function Form({ onSubmit, children }: { onSubmit: (data: FormData) => void; children: ReactNode }) {
  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    onSubmit(new FormData(e.currentTarget));
  };
  return <form className={styles.form} onSubmit={submit}>{children}</form>;
}

interface Labelled {
  label: string;
  hint?: string;
  inside?: boolean;
}

function Field({ label, hint, inside, id, children }: Labelled & { id: string; children: ReactNode }) {
  return (
    <div className={styles.field}>
      <label className={inside ? 'hidden' : styles.label} htmlFor={id}>{label}</label>
      {children}
      {hint && <span className={styles.hint} id={`${id}-hint`}>{hint}</span>}
    </div>
  );
}

export function TextField({ label, hint, inside, ...rest }: Labelled & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId();
  return (
    <Field label={label} hint={hint} inside={inside} id={id}>
      <input className={styles.input} id={id} placeholder={inside ? label : undefined} aria-describedby={hint && `${id}-hint`} {...rest} />
    </Field>
  );
}

export function TextArea({ label, hint, ...rest }: Labelled & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId();
  return (
    <Field label={label} hint={hint} id={id}>
      <textarea className={styles.input} id={id} aria-describedby={hint && `${id}-hint`} {...rest} />
    </Field>
  );
}

export function SelectField({ label, hint, ...rest }: Labelled & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId();
  return <Field label={label} hint={hint} id={id}><select className={styles.input} id={id} {...rest} /></Field>;
}

export function Check({ children, ...rest }: InputHTMLAttributes<HTMLInputElement>) {
  return <label className={styles.check}><input type="checkbox" {...rest} /><span>{children}</span></label>;
}

export const Problem = ({ children }: { children?: ReactNode }) =>
  children ? <p className={styles.problem} role="alert">{children}</p> : null;

export function Search({ label, value, onChange }: { label: string; value: string; onChange: (v: string) => void }) {
  return (
    <div className={styles.search}>
      <Icon name="search" />
      <input
        className={styles.input} type="search" placeholder={label} aria-label={label} value={value}
        onChange={(e) => { onChange(e.target.value); }}
      />
    </div>
  );
}
