import { createContext, useCallback, useContext, useRef, useState, type ReactNode } from 'react';
import styles from './Toasts.module.css';

type Mood = 'good' | 'bad';
type Say = (text: string, mood?: Mood) => void;

const Context = createContext<Say>(() => undefined);
export const useToast = () => useContext(Context);

export function Toasts({ children }: { children: ReactNode }) {
  const [list, setList] = useState<{ id: number; text: string; mood: Mood }[]>([]);
  const next = useRef(0);
  const say = useCallback<Say>((text, mood = 'good') => {
    const id = next.current++;
    setList((l) => [...l, { id, text, mood }].slice(-4));
    setTimeout(() => { setList((l) => l.filter((t) => t.id !== id)); }, mood === 'bad' ? 7000 : 3500);
  }, []);
  return (
    <Context value={say}>
      {children}
      <div className={styles.stack} role="status" aria-live="polite">
        {list.map((t) => <div key={t.id} className={t.mood === 'bad' ? `${styles.toast} ${styles.bad}` : styles.toast}>{t.text}</div>)}
      </div>
    </Context>
  );
}
