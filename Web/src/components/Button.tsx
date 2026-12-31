import type { ButtonHTMLAttributes, ReactNode } from 'react';
import { Link, type LinkProps } from 'react-router';
import styles from './Button.module.css';

interface Look {
  look?: 'main' | 'danger' | 'teal' | 'outline';
  small?: boolean;
  wide?: boolean;
}

const classes = ({ look, small, wide }: Look) =>
  [styles.button, look && styles[look], small && styles.small, wide && styles.wide].filter(Boolean).join(' ');

export function Button({ look, small, wide, type = 'button', ...rest }: Look & ButtonHTMLAttributes<HTMLButtonElement>) {
  return <button type={type} className={classes({ look, small, wide })} {...rest} />;
}

export function ButtonLink({ look, small, wide, ...rest }: Look & LinkProps) {
  return <Link className={classes({ look, small, wide })} {...rest} />;
}

export function Download({ href, children, ...look }: Look & { href: string; children: ReactNode }) {
  return <a className={classes(look)} href={href} download>{children}</a>;
}

export const Buttons = ({ children }: { children: ReactNode }) => <div className={styles.row}>{children}</div>;

export const Stack = ({ children }: { children: ReactNode }) => <div className={styles.stack}>{children}</div>;

export function Choice<T extends string>({ label, options, now, onChange }: {
  label: string; options: Record<T, string>; now: T; onChange: (to: T) => void;
}) {
  return (
    <div className={styles.choice} role="group" aria-label={label}>
      {(Object.entries(options) as [T, string][]).map(([id, name]) => (
        <Button key={id} look={id === now ? 'main' : undefined} aria-pressed={id === now} onClick={() => { onChange(id); }}>{name}</Button>
      ))}
    </div>
  );
}
