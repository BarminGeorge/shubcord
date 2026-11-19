import { type KeyboardEvent, type ReactElement, useEffect, useRef, useState } from 'react';

import { getUserColor } from '../lib/chat-utils';
import { useChatStore } from '../model/chat-store';
import type { ChatMessage } from '../model/types';
import { UserAvatar } from './UserAvatar';

interface MessageItemProps {
  message: ChatMessage;
  prevMessage?: ChatMessage;
}

function toMin(t: string): number {
  const parts = t.split(':');
  return (parseInt(parts[0] ?? '0', 10) || 0) * 60 + (parseInt(parts[1] ?? '0', 10) || 0);
}

function isGroupable(a?: ChatMessage, b?: ChatMessage): boolean {
  if (!a || !b) {
    return false;
  }
  return (
    !a.del &&
    !b.del &&
    a.u === b.u &&
    a.t.length === 5 &&
    b.t.length === 5 &&
    Math.abs(toMin(b.t) - toMin(a.t)) <= 5
  );
}

function MessageItem({ message, prevMessage }: MessageItemProps): ReactElement {
  const selectedMsgId = useChatStore((state) => state.selectedMsgId);
  const editingMsgId = useChatStore((state) => state.editingMsgId);
  const users = useChatStore((state) => state.users);
  const selectMessage = useChatStore((state) => state.selectMessage);
  const startEdit = useChatStore((state) => state.startEdit);
  const cancelEdit = useChatStore((state) => state.cancelEdit);
  const saveEdit = useChatStore((state) => state.saveEdit);
  const retryMessage = useChatStore((state) => state.retryMessage);
  const openDialog = useChatStore((state) => state.openDialog);
  const addToast = useChatStore((state) => state.addToast);

  const [editText, setEditText] = useState(message.x);
  const editTextareaRef = useRef<HTMLTextAreaElement>(null);

  const isEditing = editingMsgId === message.id;
  const isSelected = selectedMsgId === message.id;
  const isContinuation = isGroupable(prevMessage, message);
  const isOwn = message.u === 'me';
  const author = users[message.u];
  const authorName = author?.name ?? (isOwn ? 'вы' : message.u);
  const authorColor = getUserColor(message.u);

  useEffect(() => {
    if (isEditing) {
      setEditText(message.x);
      setTimeout(() => {
        const el = editTextareaRef.current;
        if (el) {
          el.focus();
          el.setSelectionRange(el.value.length, el.value.length);
          el.style.height = 'auto';
          el.style.height = `${Math.min(el.scrollHeight, 154)}px`;
        }
      }, 0);
    }
  }, [isEditing, message.x]);

  function handleCopy(): void {
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(message.x).catch(() => {});
    }
    addToast({
      ic: '✓',
      cls: 'ok',
      text: 'Текст скопирован.',
    });
  }

  function handleEditKeyDown(e: KeyboardEvent<HTMLTextAreaElement>): void {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault();
      saveEdit(editText);
      return;
    }
    if (e.key === 'Escape') {
      e.preventDefault();
      cancelEdit();
    }
  }

  const articleClasses = [
    'm',
    isContinuation ? 'cont' : '',
    message.del ? 'del' : '',
    isSelected ? 'is-sel' : '',
    message.fresh ? 'is-new' : '',
    message.st && message.st !== 'sent' ? 'is-pending' : '',
  ]
    .filter(Boolean)
    .join(' ');

  return (
    <article
      className={articleClasses}
      data-id={message.id}
      tabIndex={-1}
      onClick={(e): void => {
        const target = e.target as HTMLElement;
        if (!target.closest('textarea, button, a')) {
          selectMessage(isSelected ? null : message.id);
        }
      }}
    >
      {isContinuation ? (
        <span className="gut">{message.t}</span>
      ) : (
        <UserAvatar userId={message.u} size={32} />
      )}

      <div>
        {!isContinuation && (
          <div className="m-hd">
            {isOwn ? (
              <b className="grad">{authorName}</b>
            ) : (
              <b style={{ color: authorColor ?? undefined }}>{authorName}</b>
            )}
            <time>{message.t}</time>
            {message.ed && !message.del && <span className="ed">· изменено</span>}
          </div>
        )}

        {isEditing ? (
          <div className="m-edit">
            <textarea
              ref={editTextareaRef}
              id="editBox"
              rows={2}
              aria-label="Изменить сообщение"
              value={editText}
              onChange={(e): void => {
                setEditText(e.target.value);
                e.target.style.height = 'auto';
                e.target.style.height = `${Math.min(e.target.scrollHeight, 154)}px`;
              }}
              onKeyDown={handleEditKeyDown}
            />
            <span className="fld-hint">
              <kbd>enter</kbd> сохранить · <kbd>esc</kbd> отмена · <kbd>shift+enter</kbd> перенос
            </span>
          </div>
        ) : (
          <div className="m-tx">
            {message.del ? '╌╌ сообщение удалено ╌╌' : message.x}
            {isContinuation && message.ed && !message.del && (
              <span className="dim" style={{ fontSize: '11.5px' }}>
                {' '}
                · изменено
              </span>
            )}
          </div>
        )}

        {isOwn && !message.del && message.st && (
          <div className="m-st">
            {message.st === 'sending' && <span>отправка…</span>}
            {message.st === 'queued' && (
              <span className="q">◷ отправится, когда появится связь</span>
            )}
            {message.st === 'failed' && (
              <>
                <span className="err">✕ не отправлено</span>
                <button
                  type="button"
                  className="lnk"
                  onClick={(): void => retryMessage(message.id)}
                >
                  повторить
                </button>
              </>
            )}
          </div>
        )}
      </div>

      {!message.del && !isEditing && (
        <div className="m-acts" role="toolbar" aria-label="Действия с сообщением">
          <button type="button" onClick={handleCopy}>
            копировать<kbd>c</kbd>
          </button>
          {isOwn && (
            <>
              <button type="button" onClick={(): void => startEdit(message.id)}>
                изменить<kbd>e</kbd>
              </button>
              <button
                type="button"
                className="dn"
                onClick={(): void => openDialog('deleteMsg', { mid: message.id })}
              >
                удалить<kbd>d</kbd>
              </button>
            </>
          )}
        </div>
      )}
    </article>
  );
}

export { MessageItem };
