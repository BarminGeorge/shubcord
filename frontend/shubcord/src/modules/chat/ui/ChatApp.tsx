import { type ReactElement, useEffect } from 'react';

import { useChatStore } from '../model/chat-store';
import { AppDialogs } from './AppDialogs';
import { ChatView } from './ChatView';
import { EmptyView } from './EmptyView';
import { JournalView } from './JournalView';
import { RightSidebar } from './RightSidebar';
import { ServerNav } from './ServerNav';
import { ToastContainer } from './ToastContainer';
import './chat.css';

interface ChatAppProps {
  onChannelChange?: (serverId: string, channelId: string) => void;
  onTyping?: () => void;
  onSignOut?: () => void;
  userName?: string;
}

const CYR: Record<string, string> = {
  й: 'KeyQ',
  ц: 'KeyW',
  у: 'KeyE',
  к: 'KeyR',
  е: 'KeyT',
  н: 'KeyY',
  г: 'KeyU',
  ш: 'KeyI',
  щ: 'KeyO',
  з: 'KeyP',
  ф: 'KeyA',
  ы: 'KeyS',
  в: 'KeyD',
  а: 'KeyF',
  п: 'KeyG',
  р: 'KeyH',
  о: 'KeyJ',
  л: 'KeyK',
  д: 'KeyL',
  я: 'KeyZ',
  ч: 'KeyX',
  с: 'KeyC',
  м: 'KeyV',
  и: 'KeyB',
  т: 'KeyN',
  ь: 'KeyM',
};

function ChatApp({ onChannelChange, onTyping, onSignOut, userName }: ChatAppProps): ReactElement {
  const view = useChatStore((state) => state.view);
  const navOpen = useChatStore((state) => state.navOpen);
  const servers = useChatStore((state) => state.servers);
  const curServerId = useChatStore((state) => state.curServerId);
  const curChannelId = useChatStore((state) => state.curChannelId);
  const messages = useChatStore((state) => state.messages);
  const selectedMsgId = useChatStore((state) => state.selectedMsgId);
  const editingMsgId = useChatStore((state) => state.editingMsgId);
  const dialog = useChatStore((state) => state.dialog);
  const setNavOpen = useChatStore((state) => state.setNavOpen);
  const setView = useChatStore((state) => state.setView);
  const selectMessage = useChatStore((state) => state.selectMessage);
  const startEdit = useChatStore((state) => state.startEdit);
  const cancelEdit = useChatStore((state) => state.cancelEdit);
  const closeDialog = useChatStore((state) => state.closeDialog);
  const openDialog = useChatStore((state) => state.openDialog);
  const openChannel = useChatStore((state) => state.openChannel);
  const setUserName = useChatStore((state) => state.setUserName);
  const addToast = useChatStore((state) => state.addToast);
  const initChat = useChatStore((state) => state.initChat);

  useEffect(() => {
    initChat().catch(() => {});
  }, [initChat]);

  useEffect(() => {
    onChannelChange?.(curServerId, curChannelId);
  }, [curServerId, curChannelId, onChannelChange]);

  useEffect(() => {
    if (userName) {
      setUserName(userName);
    }
  }, [userName, setUserName]);

  // Global keyboard shortcuts
  useEffect(() => {
    function handleKeyDown(e: globalThis.KeyboardEvent): void {
      const target = e.target as HTMLElement | null;

      // Alt + mnemonic letter
      if (e.altKey && !e.ctrlKey && !e.metaKey && /^Key[A-Z]$/.test(e.code)) {
        const scope = document.querySelector('#scrim .dlg') || document.getElementById('root');
        if (scope) {
          const btns = scope.querySelectorAll<HTMLButtonElement>('[data-mn]');
          for (let i = 0; i < btns.length; i += 1) {
            const btn = btns[i];
            const mn = btn?.getAttribute('data-mn');
            if (btn && mn && CYR[mn] === e.code) {
              e.preventDefault();
              btn.click();
              return;
            }
          }
        }
      }

      // Escape
      if (e.key === 'Escape') {
        if (dialog) {
          e.preventDefault();
          closeDialog();
          return;
        }
        if (navOpen) {
          e.preventDefault();
          setNavOpen(false);
          return;
        }
        if (editingMsgId) {
          e.preventDefault();
          cancelEdit();
          return;
        }
        if (view === 'journal') {
          e.preventDefault();
          setView('chat');
          return;
        }
        if (selectedMsgId) {
          e.preventDefault();
          selectMessage(null);
          return;
        }
      }

      // Alt + ArrowUp / ArrowDown for channel navigation
      if (e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown') && servers.length > 0) {
        const s = servers.find((item) => item.id === curServerId);
        if (s && s.channels.length > 0) {
          const idx = s.channels.findIndex((c) => c.id === curChannelId);
          const total = s.channels.length;
          const nextIdx = e.key === 'ArrowUp' ? (idx - 1 + total) % total : (idx + 1) % total;
          const nextChannel = s.channels[nextIdx];
          if (nextChannel) {
            e.preventDefault();
            openChannel(s.id, nextChannel.id);
            return;
          }
        }
      }

      // Selected message actions: e (edit), d (delete), c (copy)
      if (
        selectedMsgId &&
        !dialog &&
        target?.tagName !== 'TEXTAREA' &&
        target?.tagName !== 'INPUT'
      ) {
        const key = `${curServerId}/${curChannelId}`;
        const currentList = messages[key] ?? [];
        const msg = currentList.find((m) => m.id === selectedMsgId);

        if (!msg || msg.del) {
          return;
        }

        if (e.code === 'KeyE' && msg.u === 'me') {
          e.preventDefault();
          startEdit(msg.id);
          selectMessage(null);
        } else if (e.code === 'KeyD' && msg.u === 'me') {
          e.preventDefault();
          openDialog('deleteMsg', { mid: msg.id });
        } else if (e.code === 'KeyC') {
          if (typeof navigator !== 'undefined' && navigator.clipboard) {
            navigator.clipboard.writeText(msg.x).catch(() => {});
          }
          addToast({
            ic: '✓',
            cls: 'ok',
            text: 'Текст скопирован.',
          });
        }
      }
    }

    window.addEventListener('keydown', handleKeyDown);
    return (): void => window.removeEventListener('keydown', handleKeyDown);
  }, [
    dialog,
    navOpen,
    editingMsgId,
    view,
    selectedMsgId,
    servers,
    curServerId,
    curChannelId,
    messages,
    closeDialog,
    setNavOpen,
    cancelEdit,
    setView,
    selectMessage,
    openChannel,
    startEdit,
    openDialog,
    addToast,
  ]);

  const showEmpty = servers.length === 0;

  return (
    <div className="gl-app-wrapper">
      <div className={`app${navOpen ? 'nav-open' : ''}`}>
        <div
          className="nav-scrim"
          id="navScrim"
          onClick={(): void => setNavOpen(false)}
          aria-hidden="true"
        />

        <aside className="col col-l">
          <ServerNav onSignOut={onSignOut} />
        </aside>

        <main className="chatcol">
          {showEmpty && <EmptyView />}
          {!showEmpty && view === 'journal' && <JournalView />}
          {!showEmpty && view === 'chat' && <ChatView onTyping={onTyping} />}
        </main>

        <aside className="col col-r">
          <RightSidebar />
        </aside>
      </div>

      <AppDialogs />
      <ToastContainer />
    </div>
  );
}

export { ChatApp };
