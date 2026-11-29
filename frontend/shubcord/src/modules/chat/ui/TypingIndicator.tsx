import { useQuery } from '@tanstack/react-query';
import { type ReactElement, useEffect, useState } from 'react';

import { apiGetServerMemberNames } from '../lib/chat-api';
import { getUserColor } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';

const POOL = 'абвгдежзиклмнопрстуфхцчшщэюяABCDEFGHJKLMNPQRSTUVWXYZ0123456789#@$%&*+=?§';

function TypingIndicator(): ReactElement {
  const typers = useChatStore((state) => state.typers);
  const serverId = useChatStore((state) => state.curServerId);
  const users = useChatStore((state) => state.users);
  const offline = useChatStore((state) => state.offline);

  const [scramble, setScramble] = useState('k#4@xЖ§2');

  const activeTypers = !offline ? typers.filter((u) => u !== 'me') : [];

  const { data: memberNames } = useQuery({
    queryKey: ['typing-member-names', serverId],
    queryFn: ({ signal }) => apiGetServerMemberNames(serverId, signal),
    enabled: Boolean(serverId) && activeTypers.length > 0,
    staleTime: 30_000,
  });

  useEffect(() => {
    if (activeTypers.length === 0) {
      return;
    }

    const timer = setInterval(() => {
      let str = '';
      for (let i = 0; i < 8; i += 1) {
        str += POOL[Math.floor(Math.random() * POOL.length)];
      }
      setScramble(str);
    }, 70);

    return (): void => clearInterval(timer);
  }, [activeTypers.length]);

  if (activeTypers.length === 0) {
    return <div className="typing" />;
  }

  function renderName(userId: string): ReactElement {
    const user = users[userId];
    const firstName = (memberNames?.[userId] ?? user?.name)?.split(' ')[0] || 'Кто-то';
    const color = getUserColor(userId);

    return (
      <b key={userId} style={{ color: color ?? undefined }}>
        {firstName}
      </b>
    );
  }

  return (
    <div className="typing">
      {activeTypers.length === 1 && <>{renderName(activeTypers[0] ?? '')} печатает </>}
      {activeTypers.length === 2 && (
        <>
          {renderName(activeTypers[0] ?? '')} и {renderName(activeTypers[1] ?? '')} печатают{' '}
        </>
      )}
      {activeTypers.length > 2 && (
        <>
          {renderName(activeTypers[0] ?? '')}, {renderName(activeTypers[1] ?? '')} и ещё{' '}
          {activeTypers.length - 2} печатают{' '}
        </>
      )}
      <span className="scr grad" id="scr">
        {scramble}
      </span>
    </div>
  );
}

export { TypingIndicator };
