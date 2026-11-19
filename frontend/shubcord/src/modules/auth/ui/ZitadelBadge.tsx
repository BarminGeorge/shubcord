import type { ReactElement } from 'react';

function ZitadelBadge(): ReactElement {
  return (
    <a
      className="gl-zitadel"
      href="https://zitadel.com"
      target="_blank"
      rel="noreferrer noopener"
      aria-label="Аутентификация работает на ZITADEL"
    >
      <img className="gl-zitadel__mark" src="/zitadel.svg" alt="" width={18} height={18} />
      <span>
        Работает на <b>ZITADEL</b>
      </span>
    </a>
  );
}

export { ZitadelBadge };
