import { useState, type ReactNode } from 'react';
import { BRAND } from './Brand';
import { Icon, type IconName } from './Icon';
import styles from './Layout.module.css';

export const Page = ({ children }: { children: ReactNode }) => <div className={styles.page}>{children}</div>;

export function Title({ name, light = false, side, children }: { name: string; light?: boolean; side?: ReactNode; children?: ReactNode }) {
  return (
    <header className={light ? `${styles.title} ${styles.light}` : styles.title}>
      <title>{`${name} - ${BRAND}`}</title>
      <div className={styles.names}>
        <h1>{name}</h1>
        {children && <p>{children}</p>}
      </div>
      {side}
    </header>
  );
}

export function Section({ title, bold = false, side, children }: { title?: string; bold?: boolean; side?: ReactNode; children: ReactNode }) {
  return (
    <section className={styles.section}>
      {title && <div className={bold ? `${styles.heading} ${styles.bold}` : styles.heading}><h2>{title}</h2>{side}</div>}
      {children}
    </section>
  );
}

export function Fold({ title, children }: { title: string; children: ReactNode }) {
  const [open, setOpen] = useState(true);
  return (
    <section className={styles.section}>
      <div className={styles.heading}>
        <h2>
          <button type="button" className={styles.fold} aria-expanded={open} onClick={() => { setOpen(!open); }}>
            <i><Icon name={open ? 'minus' : 'plus'} size={14} /></i>{title}
          </button>
        </h2>
      </div>
      {open && children}
    </section>
  );
}

export function Panel({ title, children }: { title: string; children: ReactNode }) {
  return <section className={styles.panel}><h2>{title}</h2><div className={styles.inside}>{children}</div></section>;
}

export function Card({ title, children }: { title: string; children: ReactNode }) {
  return <section className={styles.card}><h2>{title}</h2><div className={styles.inside}>{children}</div></section>;
}

export function Note({ title, children }: { title?: string; children: ReactNode }) {
  return <div className={styles.note}>{title && <h2><Icon name="info" size={18} />{title}</h2>}{children}</div>;
}

export function Empty({ title, children, action }: { title: string; children: ReactNode; action?: ReactNode }) {
  return <Note title={title}><p>{children}</p>{action && <div className={styles.action}>{action}</div>}</Note>;
}

export const Waiting = () => <div className={styles.waiting} aria-busy="true" />;

export const Columns = ({ children }: { children: ReactNode }) => <div className={styles.columns}>{children}</div>;
export const Prose = ({ children }: { children: ReactNode }) => <p className={styles.prose}>{children}</p>;

export type Fact = [icon: IconName, name: string, value: ReactNode];

export function Facts({ items }: { items: Fact[] }) {
  return (
    <dl className={styles.facts}>
      {items.filter(([, , value]) => value !== undefined && value !== '').map(([icon, name, value]) => (
        <div key={name}><dt><Icon name={icon} />{name}</dt><dd>{value}</dd></div>
      ))}
    </dl>
  );
}

export const Tag = ({ children }: { children: ReactNode }) => <span className={styles.tag}>{children}</span>;
export const Badge = ({ children }: { children: ReactNode }) => <span className={styles.badge}>{children}</span>;
