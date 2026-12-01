import type { ReactElement } from 'react';

import { getUserColor } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';
import { UserAvatar } from './UserAvatar';

function RightSidebar(): ReactElement | null {
  const curServerId = useChatStore((state) => state.curServerId);
  const servers = useChatStore((state) => state.servers);
  const logsMap = useChatStore((state) => state.logs);
  const users = useChatStore((state) => state.users);
  const typers = useChatStore((state) => state.typers);
  const offline = useChatStore((state) => state.offline);
  const presence = useChatStore((state) => state.presence);
  const meId = useChatStore((state) => state.meId);
  const openJournal = useChatStore((state) => state.openJournal);

  const server = servers.find((s) => s.id === curServerId);
  if (!server) {
    return null;
  }

  const serverPresence = presence?.serverId === server.id ? presence : null;
  const activeTypers = !offline ? typers : [];
  const serverLogs = logsMap[server.id] ?? [];
  const recentLogs = serverLogs.slice(-5).reverse();

  return (
    <>
      <section className="bx p-usr">
        <div className="bx-t">
          <b>участники</b>
          <span className="r">{server.members.length}</span>
        </div>
        <div className="bx-t">
          <span>
            онлайн: {serverPresence?.onlineUserIds.length ?? 'нет данных'}
            {serverPresence?.stale ? ' (устарело)' : ''}
          </span>
        </div>
        <div className="ul scroll">
          {server.members.map((id) => {
            const user = users[id];
            const name = user?.name ?? (id === 'me' ? 'вы' : id);
            const isTyping = activeTypers.includes(id);
            const isOwner = id === server.owner;
            const isMe = id === 'me';
            const color = getUserColor(id);
            const status = serverPresence
              ? serverPresence.onlineUserIds.includes(isMe ? meId : id)
                ? 'онлайн'
                : 'офлайн'
              : null;
            const role = isOwner ? 'владелец' : isMe ? 'это вы' : null;

            return (
              <div key={id} className="u">
                <UserAvatar userId={id} size={28} />
                <div className="nm">
                  {isMe ? (
                    <b className="grad">{name}</b>
                  ) : (
                    <b style={{ color: color ?? undefined }}>{name}</b>
                  )}
                  {isTyping && <small className="t">печатает…</small>}
                  {!isTyping && (status || role) && (
                    <small>{[status, role].filter(Boolean).join(' · ')}</small>
                  )}
                </div>
              </div>
            );
          })}
        </div>
      </section>

      <section className="bx p-log">
        <div className="bx-t">
          <b>журнал</b>
        </div>
        <div className="jr">
          {recentLogs.map((e) => {
            const whoName =
              e.who === 'me'
                ? (users.me?.name ?? 'вы')
                : (users[e.who]?.name.split(' ')[0] ?? e.who);

            return (
              <div key={e.id}>
                <span className="t">{e.t.slice(0, 5)}</span>
                <span>
                  {whoName} {e.x}
                </span>
              </div>
            );
          })}
        </div>
        <button type="button" className="lnk jr-more" onClick={(): void => openJournal(server.id)}>
          весь журнал →
        </button>
      </section>
    </>
  );
}

export { RightSidebar };
