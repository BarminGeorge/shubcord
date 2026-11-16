import type { ReactElement } from 'react';

import { useChatStore } from '../model/chat-store';

function ToastContainer(): ReactElement {
  const toasts = useChatStore((state) => state.toasts);
  const removeToast = useChatStore((state) => state.removeToast);

  if (toasts.length === 0) {
    return <div id="toasts" aria-live="polite" />;
  }

  return (
    <div id="toasts" aria-live="polite">
      {toasts.map((toast) => (
        <div key={toast.id} className="toast" role="status">
          <span className={`ic ${toast.cls}`}>{toast.ic}</span>
          <span>{toast.text}</span>
          {toast.actLabel && toast.onAction && (
            <button
              type="button"
              className="lnk"
              onClick={(): void => {
                toast.onAction?.();
                removeToast(toast.id);
              }}
            >
              {toast.actLabel}
            </button>
          )}
        </div>
      ))}
    </div>
  );
}

export { ToastContainer };
