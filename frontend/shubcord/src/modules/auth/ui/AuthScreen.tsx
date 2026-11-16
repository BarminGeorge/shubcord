import { Github, Loader2 } from 'lucide-react';
import type { ReactElement } from 'react';
import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';

import { isAuthConfigured, startSignIn } from '../lib/oidc';
import { loginAsDemo } from '../model/auth-store';
import { PixelBackdrop } from './PixelBackdrop';
import { PixelLogo } from './PixelLogo';
import { ZitadelBadge } from './ZitadelBadge';

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'Не удалось начать вход. Попробуйте ещё раз.';
}

function AuthScreen(): ReactElement {
  const [searchParams] = useSearchParams();
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);
  const configured = isAuthConfigured();

  useEffect(() => {
    const authError = searchParams.get('error');

    if (authError) {
      setError(authError);
    }
  }, [searchParams]);

  function handleSignIn(): void {
    setError(null);
    setPending(true);

    startSignIn().catch((signInError: unknown) => {
      setPending(false);
      setError(errorMessage(signInError));
    });
  }

  return (
    <main className="gl-auth">
      <PixelBackdrop />
      <div className="gl-auth__in">
        <PixelLogo />
        <h1 className="gl-auth__title">Серверы, каналы и живой чат</h1>
        <p className="gl-auth__lede">
          Создайте сервер, позовите друзей кодом приглашения и переписывайтесь в реальном времени.
        </p>

        <section className="gl-box gl-box--focus" aria-labelledby="auth-title">
          <div className="gl-box__title">
            <b id="auth-title">вход</b>
            <span className="gl-box__glaze" aria-hidden="true" />
          </div>
          <div className="gl-box__body">
            {!configured && (
              <p className="gl-alert" role="alert">
                Вход не настроен: не заданы authority, clientId, projectId или githubIdpId.
              </p>
            )}

            {error && (
              <p className="gl-alert" role="alert">
                {error}
              </p>
            )}

            <button
              className="gl-btn gl-btn--hot inline-flex w-full cursor-pointer items-center justify-center gap-2 px-3 pt-2 pb-[9px] whitespace-nowrap disabled:cursor-not-allowed disabled:opacity-40"
              type="button"
              onClick={handleSignIn}
              disabled={pending || !configured}
            >
              {pending ? (
                <Loader2 className="gl-btn__icon gl-btn__icon--spin" size={16} aria-hidden="true" />
              ) : (
                <Github className="gl-btn__icon" size={16} aria-hidden="true" />
              )}
              {pending ? 'Перенаправляем…' : 'Продолжить с GitHub'}
            </button>

            <button
              className="gl-btn mt-2 inline-flex w-full cursor-pointer items-center justify-center gap-2 px-3 pt-2 pb-[9px] whitespace-nowrap"
              type="button"
              onClick={() => {
                loginAsDemo();
              }}
            >
              Войти для демонстрации
            </button>
          </div>
        </section>

        <ZitadelBadge />
      </div>
    </main>
  );
}

export { AuthScreen };
