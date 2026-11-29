import type { LogType } from '../model/types';

export const LOG_TYPE_LABELS: Record<LogType, string> = {
  in: 'вход',
  out: 'выход',
  ch: 'канал',
  ed: 'правка',
  del: 'удал.',
  inv: 'инвайт',
  srv: 'сервер',
};

export function getUserColor(userId: string): string | null {
  if (userId === 'me') {
    return null;
  }

  let hash = 0;
  for (let i = 0; i < userId.length; i += 1) {
    hash = (hash * 31 + userId.charCodeAt(i)) >>> 0;
  }

  const idx = (hash % 6) + 1;
  return `var(--gl-user-${idx})`;
}

export function getUserInitials(name: string): string {
  const parts = name.trim().split(/\s+/);
  const first = parts[0]?.[0] ?? '';
  const second = parts[1]?.[0] ?? '';
  return (first + second).toUpperCase();
}

export function formatTimeNow(withSeconds = false): string {
  const d = new Date();
  const pad = (n: number): string => (n < 10 ? `0${n}` : `${n}`);
  const base = `${pad(d.getHours())}:${pad(d.getMinutes())}`;
  return withSeconds ? `${base}:${pad(d.getSeconds())}` : base;
}
