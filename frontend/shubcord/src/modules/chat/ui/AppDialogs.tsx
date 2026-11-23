import { type FormEvent, type ReactElement, useEffect, useState } from 'react';

import { useChatStore } from '../model/chat-store';

function AppDialogs(): ReactElement | null {
  const dialog = useChatStore((state) => state.dialog);
  const servers = useChatStore((state) => state.servers);
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const messages = useChatStore((state) => state.messages);
  const closeDialog = useChatStore((state) => state.closeDialog);
  const submitCreateServer = useChatStore((state) => state.submitCreateServer);
  const creatingServer = useChatStore((state) => state.creatingServer);
  const submitJoinServer = useChatStore((state) => state.submitJoinServer);
  const submitCreateChannel = useChatStore((state) => state.submitCreateChannel);
  const submitLeaveServer = useChatStore((state) => state.submitLeaveServer);
  const deleteMessage = useChatStore((state) => state.deleteMessage);
  const addToast = useChatStore((state) => state.addToast);

  const [inputVal, setInputVal] = useState(dialog?.val ?? '');

  useEffect(() => {
    setInputVal(dialog?.val ?? '');
  }, [dialog]);

  if (!dialog) {
    return null;
  }

  const targetServer =
    servers.find((s) => s.id === (dialog.sid ?? curServerId)) ??
    servers.find((s) => s.id === curServerId) ??
    servers[0];

  const currentChannelMessages = messages[`${curServerId}/${curChannelId}`] ?? [];
  const targetMessage = dialog.mid
    ? currentChannelMessages.find((m) => m.id === dialog.mid)
    : undefined;

  function handleSubmit(e: FormEvent): void {
    e.preventDefault();
    if (dialog?.type === 'createServer') {
      void submitCreateServer(inputVal);
    } else if (dialog?.type === 'join') {
      void submitJoinServer(inputVal);
    } else if (dialog?.type === 'createChannel') {
      void submitCreateChannel(inputVal);
    }
  }

  function handleCopyInvite(): void {
    if (dialog?.val) {
      if (typeof navigator !== 'undefined' && navigator.clipboard) {
        navigator.clipboard.writeText(dialog.val).catch(() => {});
      }
      closeDialog();
      addToast({
        ic: '✓',
        cls: 'ok',
        text: `Код ${dialog.val} скопирован.`,
      });
    }
  }

  function handleDeleteMsg(): void {
    if (dialog?.mid) {
      void deleteMessage(dialog.mid);
    }
  }

  function handleDoLeave(): void {
    void submitLeaveServer(dialog?.sid);
  }

  const isDanger = dialog.type === 'deleteMsg' || dialog.type === 'leave';

  let title = '';
  if (dialog.type === 'createServer') {
    title = 'новый сервер';
  } else if (dialog.type === 'join') {
    title = 'войти по коду';
  } else if (dialog.type === 'invite') {
    title = 'пригласить';
  } else if (dialog.type === 'createChannel') {
    title = 'новый канал';
  } else if (dialog.type === 'deleteMsg') {
    title = 'удалить сообщение';
  } else if (dialog.type === 'leave') {
    title = 'выйти с сервера';
  }

  return (
    <div
      className="scrim"
      id="scrim"
      onClick={(e): void => {
        if (e.target === e.currentTarget) {
          closeDialog();
        }
      }}
    >
      <div
        className={['dlg', isDanger ? 'dn' : ''].filter(Boolean).join(' ')}
        role="dialog"
        aria-modal="true"
        aria-label={title}
      >
        <div className="bx-t">
          <b>{title}</b>
          <span className="gz" aria-hidden="true" />
          <span className="r">esc</span>
        </div>

        {dialog.type === 'createServer' && (
          <>
            <form onSubmit={handleSubmit} noValidate>
              <div className={['fld', dialog.err ? 'is-err' : ''].filter(Boolean).join(' ')}>
                <label htmlFor="server-name-input">название</label>
                <div className="in">
                  <span className="pm">{dialog.err ? '!' : '›'}</span>
                  <input
                    id="server-name-input"
                    value={inputVal}
                    onChange={(e): void => setInputVal(e.target.value)}
                    placeholder="например, Курс по сетям"
                    autoComplete="off"
                    spellCheck={false}
                    disabled={creatingServer}
                    autoFocus
                  />
                </div>
                {dialog.err ? (
                  <span className="fld-err">{dialog.err}</span>
                ) : (
                  <span className="fld-hint">От 2 до 40 символов. Канал #общее создастся сам.</span>
                )}
              </div>
              <div className="dlg-acts">
                <button type="button" className="k" data-mn="о" onClick={(): void => closeDialog()}>
                  Отмена
                </button>
                <button type="submit" className="k k-hot" data-mn="с" disabled={creatingServer}>
                  {creatingServer ? 'Создаём…' : 'Создать'}
                </button>
              </div>
            </form>
            <div className="dlg-help">
              <kbd>enter</kbd> создать · <kbd>esc</kbd> закрыть
            </div>
          </>
        )}

        {dialog.type === 'join' && (
          <form onSubmit={handleSubmit} noValidate>
            <div className={['fld', dialog.err ? 'is-err' : ''].filter(Boolean).join(' ')}>
              <label htmlFor="join-code-input">код приглашения</label>
              <div className="in">
                <span className="pm">{dialog.err ? '!' : '›'}</span>
                <input
                  id="join-code-input"
                  value={inputVal}
                  onChange={(e): void => setInputVal(e.target.value)}
                  placeholder="K7-QX-42"
                  autoComplete="off"
                  spellCheck={false}
                  autoFocus
                />
              </div>
              {dialog.err ? (
                <span className="fld-err">{dialog.err}</span>
              ) : (
                <span className="fld-hint">Введите код из 10 символов.</span>
              )}
            </div>
            <div className="dlg-acts">
              <button type="button" className="k" data-mn="о" onClick={(): void => closeDialog()}>
                Отмена
              </button>
              <button type="submit" className="k k-hot" data-mn="в">
                Войти
              </button>
            </div>
          </form>
        )}

        {dialog.type === 'invite' && targetServer && (
          <>
            <p>Отправьте код тем, кого хотите позвать в «{targetServer.name}».</p>
            <div className="code grad" aria-label="Код приглашения">
              {dialog.err ?? (dialog.val || 'Создаём приглашение…')}
            </div>
            <p className="dim" style={{ fontSize: '12px', textAlign: 'center' }}>
              код действует 7 дней · создание записано в журнал
            </p>
            <div className="dlg-acts">
              <button type="button" className="k" data-mn="з" onClick={(): void => closeDialog()}>
                Закрыть
              </button>
              <button
                type="button"
                className="k k-hot"
                data-mn="к"
                disabled={!dialog.val}
                onClick={handleCopyInvite}
              >
                Копировать
              </button>
            </div>
          </>
        )}

        {dialog.type === 'createChannel' && targetServer && (
          <form onSubmit={handleSubmit} noValidate>
            <div className={['fld', dialog.err ? 'is-err' : ''].filter(Boolean).join(' ')}>
              <label htmlFor="channel-name-input">название в «{targetServer.name}»</label>
              <div className="in">
                <span className="pm">#</span>
                <input
                  id="channel-name-input"
                  value={inputVal}
                  onChange={(e): void => setInputVal(e.target.value)}
                  placeholder="учёба"
                  autoComplete="off"
                  spellCheck={false}
                  autoFocus
                />
              </div>
              {dialog.err ? (
                <span className="fld-err">{dialog.err}</span>
              ) : (
                <span className="fld-hint">
                  Строчные буквы, цифры и дефис. Пробелы станут дефисами.
                </span>
              )}
            </div>
            <div className="dlg-acts">
              <button type="button" className="k" data-mn="о" onClick={(): void => closeDialog()}>
                Отмена
              </button>
              <button type="submit" className="k k-hot" data-mn="с">
                Создать
              </button>
            </div>
          </form>
        )}

        {dialog.type === 'deleteMsg' && (
          <>
            <p>Сообщение исчезнет у всех. В журнале останется запись, что вы его удалили.</p>
            {targetMessage && <div className="quote">{targetMessage.x}</div>}
            <div className="dlg-acts">
              <button type="button" className="k" data-mn="о" onClick={(): void => closeDialog()}>
                Оставить
              </button>
              <button type="button" className="k k-dnf" data-mn="у" onClick={handleDeleteMsg}>
                Удалить
              </button>
            </div>
          </>
        )}

        {dialog.type === 'leave' && targetServer && (
          <>
            <p>
              Вы выйдете из «{targetServer.name}». Вернуться можно только по новому коду
              приглашения.
            </p>
            <div className="dlg-acts">
              <button type="button" className="k" data-mn="о" onClick={(): void => closeDialog()}>
                Остаться
              </button>
              <button type="button" className="k k-dnf" data-mn="в" onClick={handleDoLeave}>
                Выйти
              </button>
            </div>
          </>
        )}
      </div>
    </div>
  );
}

export { AppDialogs };
