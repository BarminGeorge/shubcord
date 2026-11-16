import type { ReactElement } from 'react';

import { useChatStore } from '../model/chat-store';

function EmptyView(): ReactElement {
  const openDialog = useChatStore((state) => state.openDialog);
  const setNavOpen = useChatStore((state) => state.setNavOpen);

  return (
    <section className="bx p-chat chatbx is-focus">
      <div className="bx-t">
        <button
          type="button"
          className="menu-btn"
          id="menuBtn"
          aria-label="Открыть меню"
          onClick={(): void => setNavOpen(true)}
        >
          ☰
        </button>
        <b>добро пожаловать</b>
      </div>

      <div className="empty">
        <span className="big grad" data-t="0 серверов">
          0 серверов
        </span>
        <p>
          Вы пока не состоите ни в одном сервере. Создайте свой или войдите по коду, который даст
          владелец.
        </p>
        <div className="opts">
          <button
            type="button"
            className="opt"
            data-mn="с"
            onClick={(): void => openDialog('createServer')}
          >
            <b>Создать сервер</b>
            <span>Свой сервер с каналом #общее. Друзей позовёте кодом приглашения.</span>
          </button>
          <button
            type="button"
            className="opt"
            data-mn="в"
            onClick={(): void => openDialog('join')}
          >
            <b>Войти по коду</b>
            <span>Код выглядит так: K7-QX-42. Его можно найти в журнале сервера.</span>
          </button>
        </div>
      </div>
    </section>
  );
}

export { EmptyView };
