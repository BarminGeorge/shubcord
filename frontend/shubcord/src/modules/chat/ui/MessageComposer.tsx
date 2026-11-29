import {
  type ChangeEvent,
  type KeyboardEvent,
  type ReactElement,
  useEffect,
  useRef,
  useState,
} from 'react';

import { useChatStore } from '../model/chat-store';

interface MessageComposerProps {
  channelName: string;
  onTyping?: () => void;
}

function MessageComposer({ channelName, onTyping }: MessageComposerProps): ReactElement {
  const [text, setText] = useState('');
  const [sending, setSending] = useState(false);
  const attempt = useRef<{ body: string; key: string } | null>(null);
  const textareaRef = useRef<HTMLTextAreaElement>(null);

  const sendMessage = useChatStore((state) => state.sendMessage);
  const startEdit = useChatStore((state) => state.startEdit);
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const messages = useChatStore((state) => state.messages);
  const offline = useChatStore((state) => state.offline);

  function adjustHeight(): void {
    const el = textareaRef.current;
    if (el) {
      el.style.height = 'auto';
      el.style.height = `${Math.min(el.scrollHeight, 154)}px`;
    }
  }

  async function handleSend(): Promise<void> {
    if (offline || sending || !text.trim()) {
      return;
    }
    const body = text.trimEnd();
    if (attempt.current?.body !== body) {
      attempt.current = { body, key: crypto.randomUUID() };
    }

    setSending(true);
    try {
      if (await sendMessage(body, attempt.current.key)) {
        attempt.current = null;
        setText((current) => (current === text ? '' : current));
      }
    } finally {
      setSending(false);
    }
  }

  function handleKeyDown(e: KeyboardEvent<HTMLTextAreaElement>): void {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault();
      void handleSend();
      return;
    }

    if (e.key === 'ArrowUp' && !text) {
      const key = `${curServerId}/${curChannelId}`;
      const list = messages[key] ?? [];
      const own = list.filter((m) => m.u === 'me' && !m.del);
      const lastOwn = own[own.length - 1];
      if (lastOwn) {
        e.preventDefault();
        startEdit(lastOwn.id);
      }
    }
  }

  function handleChange(e: ChangeEvent<HTMLTextAreaElement>): void {
    setText(e.target.value);
    if (e.target.value.trim()) {
      onTyping?.();
    }
    adjustHeight();
  }

  useEffect(() => {
    adjustHeight();
  }, [text]);

  return (
    <div className="bx p-comp comp-bx focus-within">
      <div className="bx-t">
        <b>сообщение</b>
      </div>
      <div className="comp">
        <div className="comp-row">
          <span className="pm" aria-hidden="true">
            ›
          </span>
          <textarea
            ref={textareaRef}
            id="composer"
            rows={1}
            value={text}
            onChange={handleChange}
            onKeyDown={handleKeyDown}
            placeholder={`Напишите в #${channelName}`}
            aria-label={`Сообщение в #${channelName}`}
          />
        </div>
        <div className="comp-bar">
          <span className="hint">
            <kbd>enter</kbd> отправить · <kbd>shift+enter</kbd> перенос · <kbd>↑</kbd> изменить
            последнее
          </span>
          <button
            type="button"
            className="k k-hot"
            data-mn="о"
            id="sendBtn"
            disabled={offline || sending}
            onClick={(): void => {
              void handleSend();
            }}
          >
            Отправить
          </button>
        </div>
      </div>
    </div>
  );
}

export { MessageComposer };
