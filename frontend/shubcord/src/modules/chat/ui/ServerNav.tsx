import type { ReactElement } from 'react';

import { getUserInitials } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';
import { UserAvatar } from './UserAvatar';

interface ServerNavProps {
  onSignOut?: () => void;
}

function ServerNav({ onSignOut }: ServerNavProps): ReactElement {
  const servers = useChatStore((state) => state.servers);
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const view = useChatStore((state) => state.view);
  const openServer = useChatStore((state) => state.openServer);
  const openChannel = useChatStore((state) => state.openChannel);
  const openJournal = useChatStore((state) => state.openJournal);
  const openDialog = useChatStore((state) => state.openDialog);
  const me = useChatStore((state) => state.users.me);

  const isNavFocus = view !== 'journal';
  const serverCount = servers.length;

  return (
    <>
      <div className="brand">
        <span className="wm grad">SHUBCORD</span>
      </div>

      <nav
        className={`bx p-srv ${isNavFocus ? 'nav is-focus' : 'nav'}`}
        aria-label="Серверы и каналы"
      >
        <div className="bx-t">
          <b>серверы</b>
          <span className="r">{serverCount}</span>
        </div>

        <div className="tree scroll">
          {servers.map((s) => {
            const isActiveServer = s.id === curServerId;
            const hasUnread = s.channels.some((c) => Boolean(c.unread));

            return (
              <div key={s.id}>
                <button
                  type="button"
                  className="tr srv"
                  aria-expanded={s.open}
                  onClick={(): void => openServer(s.id)}
                >
                  <span className="g">{s.open ? '▾' : '▸'}</span>
                  <span className="av ini" style={{ width: '18px', height: '18px' }}>
                    {s.img ? <img src={s.img} alt="" /> : <span>{getUserInitials(s.name)}</span>}
                  </span>
                  <span className="t">{s.name}</span>
                  {!s.open && hasUnread && <span className="n">●</span>}
                </button>

                {s.open && (
                  <>
                    {s.channels.map((c) => {
                      const isOn = isActiveServer && view === 'chat' && c.id === curChannelId;
                      const isUnread = Boolean(c.unread && !isOn);

                      return (
                        <button
                          key={c.id}
                          type="button"
                          className={['tr', isOn ? 'on' : '', isUnread ? 'unread' : '']
                            .filter(Boolean)
                            .join(' ')}
                          aria-current={isOn ? 'page' : undefined}
                          onClick={(): void => openChannel(s.id, c.id)}
                        >
                          <span className="g">├─</span>
                          <span className="t">#&nbsp;{c.name}</span>
                          {isUnread && <span className="n">{c.unread}</span>}
                        </button>
                      );
                    })}

                    <button
                      type="button"
                      className={['tr', isActiveServer && view === 'journal' ? 'on' : '']
                        .filter(Boolean)
                        .join(' ')}
                      onClick={(): void => openJournal(s.id)}
                    >
                      <span className="g">└─</span>
                      <span className="t">≡&nbsp;журнал</span>
                    </button>

                    <div className="sv-acts">
                      <button
                        type="button"
                        className="tr"
                        onClick={(): void => openDialog('createChannel', { sid: s.id })}
                      >
                        <span className="g">+</span>
                        <span className="t">новый канал</span>
                      </button>
                      <button
                        type="button"
                        className="tr"
                        onClick={(): void => openDialog('invite', { sid: s.id })}
                      >
                        <span className="g">→</span>
                        <span className="t">пригласить</span>
                      </button>
                      {s.owner !== 'me' && (
                        <button
                          type="button"
                          className="tr dn"
                          onClick={(): void => openDialog('leave', { sid: s.id })}
                        >
                          <span className="g">×</span>
                          <span className="t">выйти с сервера</span>
                        </button>
                      )}
                    </div>
                  </>
                )}
              </div>
            );
          })}

          <button type="button" className="tr add" onClick={(): void => openDialog('createServer')}>
            <span className="g">+</span>
            <span className="t">создать сервер</span>
          </button>
          <button
            type="button"
            className="tr add"
            style={{ marginTop: 0 }}
            onClick={(): void => openDialog('join')}
          >
            <span className="g">›</span>
            <span className="t">войти по коду</span>
          </button>
        </div>
      </nav>

      <div className="bx mebx">
        <div className="bx-t">
          <b>вы</b>
        </div>
        <div className="row">
          <UserAvatar userId="me" size={30} />
          <div className="u">
            <div className="nm">
              <b className="grad">{me?.name ?? 'вы'}</b>
            </div>
          </div>
          {onSignOut && (
            <button type="button" className="lnk" onClick={onSignOut}>
              выйти
            </button>
          )}
        </div>
      </div>
    </>
  );
}

export { ServerNav };
