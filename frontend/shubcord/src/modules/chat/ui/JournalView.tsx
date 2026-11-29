import type { ReactElement } from 'react';

import { LOG_TYPE_LABELS, getUserColor } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';

function JournalView(): ReactElement {
  const curServerId = useChatStore((state) => state.curServerId);
  const servers = useChatStore((state) => state.servers);
  const logsMap = useChatStore((state) => state.logs);
  const users = useChatStore((state) => state.users);
  const newLogId = useChatStore((state) => state.newLogId);
  const setNavOpen = useChatStore((state) => state.setNavOpen);

  const server = servers.find((s) => s.id === curServerId) ?? servers[0];
  const serverName = server?.name ?? '';
  const rawLogs = logsMap[server?.id ?? curServerId] ?? [];
  const logs = [...rawLogs].reverse();

  return (
    <section className="bx p-log jbx is-focus">
      <div className="bx-t">
        <button
          type="button"
          className="menu-btn"
          id="menuBtn"
          aria-label="Открыть список серверов"
          onClick={(): void => setNavOpen(true)}
        >
          ☰
        </button>
        <b>
          ≡ журнал <span className="dim">· {logs.length} событий</span>
        </b>
        <span className="r">{serverName}</span>
      </div>

      <div className="jl scroll">
        <div className="jl-row h">
          <span>время</span>
          <span>тип</span>
          <span>кто</span>
          <span>событие</span>
        </div>

        {logs.length === 0 && <div className="jl-empty">Событий пока нет.</div>}

        {logs.map((e) => {
          const isNew = e.id === newLogId;
          const whoName = users[e.who]?.name ?? e.who;
          const whoColor = getUserColor(e.who);

          return (
            <div key={e.id} className={['jl-row', isNew ? 'is-new' : ''].filter(Boolean).join(' ')}>
              <span className="t">{e.t}</span>
              <span className={`ty ty-${e.ty}`}>{LOG_TYPE_LABELS[e.ty] ?? e.ty}</span>
              <span className="who" style={{ color: whoColor ?? undefined }}>
                {e.who === 'me' ? <span className="grad">{whoName}</span> : whoName}
              </span>
              <span>{e.x}</span>
            </div>
          );
        })}
      </div>
    </section>
  );
}

export { JournalView };
