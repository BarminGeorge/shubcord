import { type ReactElement, useEffect, useRef } from 'react';

import type { ChatMessage } from '../model/types';
import { MessageItem } from './MessageItem';

interface MessageFeedProps {
  messages: ChatMessage[];
  channelName: string;
}

function MessageFeed({ messages, channelName }: MessageFeedProps): ReactElement {
  const feedRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = feedRef.current;
    if (el) {
      el.scrollTop = el.scrollHeight;
    }
  }, [messages]);

  const todayStr = new Date().toLocaleDateString('ru-RU', {
    day: 'numeric',
    month: 'long',
  });

  return (
    <div className="feed scroll" id="feed" ref={feedRef}>
      <div className="feed-in">
        <div className="day">╌╌ сегодня, {todayStr} ╌╌</div>

        {messages.length === 0 && (
          <div className="day" style={{ marginTop: '24px' }}>
            в #{channelName} пока пусто — напишите первым
          </div>
        )}

        {messages.map((m, i) => (
          <MessageItem key={m.id} message={m} prevMessage={messages[i - 1]} />
        ))}
      </div>
    </div>
  );
}

export { MessageFeed };
