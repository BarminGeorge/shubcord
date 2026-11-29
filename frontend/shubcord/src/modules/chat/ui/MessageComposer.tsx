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
  const textareaRef = useRef<HTMLTextAreaElement>(null);

  const sendMessage = useChatStore((state) => state.sendMessage);
  const startEdit = useChatStore((state) => state.startEdit);
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const messages = useChatStore((state) => state.messages);

  function adjustHeight(): void {
    const el = textareaRef.current;
    if (el) {
      el.style.height = 'auto';
      el.style.height = `${Math.min(el.scrollHeight, 154)}px`;
    }
  }

  function handleSend(): void {
    if (!text.trim()) {
      return;
    }
    sendMessage(text);
    setText('');
    if (textareaRef.current) {
      textareaRef.current.style.height = '22px';
    }
  }

  function handleKeyDown(e: KeyboardEvent<HTMLTextAreaElement>): void {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault();
      handleSend();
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
          <button type="button" className="k k-hot" data-mn="о" id="sendBtn" onClick={handleSend}>
            Отправить
          </button>
        </div>
      </div>
    </div>
  );
}

export { MessageComposer };
