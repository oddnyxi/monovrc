import { useState } from 'react';
import { useMe } from '@/api/queries';
import { Icon } from '@/components/Icon';
import { ACCESS, newLocation, REGIONS, type Access, type Region } from '@/lib/format';
import { useInviteMe } from './InviteMe';
import styles from './Worlds.module.css';

const WHO: Record<Access, string> = {
  public: 'Open to everyone',
  'friends+': 'Friends of anyone inside may join',
  friends: 'Only your friends may join',
  'invite+': 'Join by invite, and guests can ask you for one',
  invite: 'Join only when you invite them',
};

export function Launch({ worldId }: { worldId: string }) {
  const me = useMe();
  const invite = useInviteMe();
  const [open, setOpen] = useState(false);
  const [access, setAccess] = useState<Access>('public');
  const [region, setRegion] = useState<Region>('us');
  const start = () => { setOpen(false); invite.mutate(newLocation(worldId, me.id, access, region)); };
  return (
    <div className={styles.launch}>
      <div className={styles.split}>
        <button type="button" disabled={invite.isPending} onClick={start}>Launch</button>
        <button type="button" aria-label="Choose who may join and where" aria-expanded={open} onClick={() => { setOpen(!open); }}><Icon name={open ? 'up' : 'down'} size={18} /></button>
      </div>
      <p>{ACCESS[access]}, {REGIONS[region]}. The invite arrives in your game.</p>
      {open && (
        <div className={styles.options}>
          <fieldset>
            <legend>Who May Join</legend>
            {(Object.keys(WHO) as Access[]).map((a) => (
              <label key={a}>
                <input className="hidden" type="radio" name="access" value={a} checked={a === access} onChange={() => { setAccess(a); }} />
                <b>{ACCESS[a]}</b><small>{WHO[a]}</small>
              </label>
            ))}
          </fieldset>
          <fieldset className={styles.regions}>
            <legend>Region</legend>
            {(Object.keys(REGIONS) as Region[]).map((r) => (
              <label key={r}><input className="hidden" type="radio" name="region" value={r} checked={r === region} onChange={() => { setRegion(r); }} />{REGIONS[r]}</label>
            ))}
          </fieldset>
        </div>
      )}
    </div>
  );
}
