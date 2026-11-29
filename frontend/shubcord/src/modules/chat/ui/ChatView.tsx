import type { ReactElement } from 'react';

import { useChatStore } from '../model/chat-store';
import { MessageComposer } from './MessageComposer';
import { MessageFeed } from './MessageFeed';
import { OfflineBanner } from './OfflineBanner';
import { TypingIndicator } from './TypingIndicator';

interface ChatViewProps {
  onTyping?: () => void;
}

function ChatView({ onTyping }: ChatViewProps): ReactElement {
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const servers = useChatStore((state) => state.servers);
  const messagesMap = useChatStore((state) => state.messages);
  const offline = useChatStore((state) => state.offline);
  const setNavOpen = useChatStore((state) => state.setNavOpen);

  const server = servers.find((s) => s.id === curServerId) ?? servers[0];
  const channel = server?.channels.find((c) => c.id === curChannelId) ?? server?.channels[0];
  const channelName = channel?.name ?? 'общее';
  const serverName = server?.name ?? '';

  const key = `${server?.id ?? curServerId}/${channel?.id ?? curChannelId}`;
  const messages = messagesMap[key] ?? [];

  return (
    <>
      <section className="bx p-chat chatbx is-focus">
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
            # {channelName} <span className="dim">· {messages.length} сообщ.</span>
          </b>
          <span className="r">{serverName}</span>
        </div>

        {offline && <OfflineBanner />}

        <MessageFeed messages={messages} channelName={channelName} />

        <TypingIndicator />
      </section>

      {channel && <MessageComposer key={key} channelName={channelName} onTyping={onTyping} />}
    </>
  );
}

export { ChatView };
