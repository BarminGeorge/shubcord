import type { ReactElement } from 'react';

import { getUserColor, getUserInitials } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';

interface UserAvatarProps {
  userId: string;
  size?: number;
  className?: string;
}

function UserAvatar({ userId, size = 32, className = '' }: UserAvatarProps): ReactElement {
  const user = useChatStore((state) => state.users[userId]);
  const color = getUserColor(userId);
  const name = user?.name ?? (userId === 'me' ? 'вы' : userId);
  const initials = getUserInitials(name);

  return (
    <span className={`avw ${className}`.trim()}>
      <span
        className={['av', user?.img ? '' : 'ini'].filter(Boolean).join(' ')}
        style={{
          width: `${size}px`,
          height: `${size}px`,
          color: user?.img ? undefined : (color ?? 'var(--gl-ink)'),
        }}
        title={name}
      >
        {user?.img ? (
          <img src={user.img} alt="" width={192} height={192} />
        ) : (
          <span style={{ fontSize: `${Math.round(size * 0.42)}px` }}>{initials}</span>
        )}
      </span>
    </span>
  );
}

export { UserAvatar };
