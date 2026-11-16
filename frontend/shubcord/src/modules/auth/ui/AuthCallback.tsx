import { Loader2 } from 'lucide-react';
import type { ReactElement } from 'react';
import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';

import { completeSignIn } from '../lib/oidc';
import { useAuthStore } from '../model/auth-store';
import { PixelBackdrop } from './PixelBackdrop';
import { PixelLogo } from './PixelLogo';
import { ZitadelBadge } from './ZitadelBadge';

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'Не удалось завершить вход.';
}

function AuthCallback(): ReactElement {
  const navigate = useNavigate();
  const setSession = useAuthStore((state) => state.setSession);
  const [error, setError] = useState<string | null>(null);
  const started = useRef(false);

  useEffect(() => {
    if (started.current) {
      return;
    }

    started.current = true;

    completeSignIn(new URLSearchParams(window.location.search))
      .then((session) => {
        setSession(session);
        navigate('/', { replace: true });
      })
      .catch((callbackError: unknown) => {
        setError(errorMessage(callbackError));
      });
  }, [navigate, setSession]);

  return (
    <main className="gl-auth">
      <PixelBackdrop />
      <div className="gl-auth__in">
        <PixelLogo />
        <h1 className="gl-auth__title">Завершаем вход</h1>
        <p className="gl-auth__lede">Проверяем ответ провайдера и создаём сессию.</p>

        <section className="gl-box gl-box--focus" aria-labelledby="callback-title">
          <div className="gl-box__title">
            <b id="callback-title">вход</b>
            <span className="gl-box__glaze" aria-hidden="true" />
          </div>
          <div className="gl-box__body">
            {error ? (
              <>
                <p className="gl-alert" role="alert">
                  {error}
                </p>
                <button
                  className="gl-btn inline-flex w-full cursor-pointer items-center justify-center gap-2 px-3 pt-2 pb-[9px] whitespace-nowrap disabled:cursor-not-allowed disabled:opacity-40"
                  type="button"
                  onClick={() => {
                    navigate('/', { replace: true });
                  }}
                >
                  Вернуться на экран входа
                </button>
              </>
            ) : (
              <p className="gl-status" role="status">
                <Loader2 className="gl-btn__icon gl-btn__icon--spin" size={16} aria-hidden="true" />
                Подождите, это займёт секунду.
              </p>
            )}
          </div>
        </section>

        <ZitadelBadge />
      </div>
    </main>
  );
}

export { AuthCallback };
