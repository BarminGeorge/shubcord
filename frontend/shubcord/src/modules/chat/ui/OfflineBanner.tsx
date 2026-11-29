import { type ReactElement, useEffect, useState } from 'react';

const SPINS = ['⣾', '⣽', '⣻', '⢿', '⡿', '⣟', '⣯', '⣷'];

function OfflineBanner(): ReactElement {
  const [spinIdx, setSpinIdx] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => {
      setSpinIdx((idx) => (idx + 1) % SPINS.length);
    }, 80);

    return (): void => clearInterval(timer);
  }, []);

  return (
    <div className="banner" role="status">
      <span className="sp" id="spinOff">
        {SPINS[spinIdx]}
      </span>
      <span>Чат синхронизируется. Черновик можно отправить после восстановления связи.</span>
    </div>
  );
}

export { OfflineBanner };
