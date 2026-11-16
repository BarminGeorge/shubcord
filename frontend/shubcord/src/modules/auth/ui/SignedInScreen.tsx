import type { ReactElement } from 'react';

import { useAuthStore } from '../model/auth-store';
import { ZitadelBadge } from './ZitadelBadge';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const clearSession = useAuthStore((state) => state.clearSession);

  function handleSignOut(): void {
    clearSession();
  }

  return (
    <main className="gl-signed">
      <section className="gl-box gl-box--focus gl-signed__box" aria-labelledby="signed-title">
        <div className="gl-box__title">
          <b id="signed-title">shubcord</b>
          <span className="gl-box__glaze" aria-hidden="true" />
        </div>
        <div className="gl-box__body gl-signed__body">
          <p className="gl-signed__eyebrow">вход выполнен</p>
          <p className="gl-signed__name">{user?.name ?? 'Пользователь'}</p>
          {user?.email && <p className="gl-signed__meta">{user.email}</p>}
          <p className="gl-box__hint">
            Это временный экран: серверы, каналы и чат появятся в следующих задачах.
          </p>
          <button
            className="gl-btn inline-flex w-auto min-w-[120px] cursor-pointer items-center justify-center gap-2 px-3 pt-2 pb-[9px] whitespace-nowrap disabled:cursor-not-allowed disabled:opacity-40"
            type="button"
            onClick={handleSignOut}
          >
            Выйти
          </button>
        </div>
      </section>
      <ZitadelBadge />
    </main>
  );
}

export { SignedInScreen };
