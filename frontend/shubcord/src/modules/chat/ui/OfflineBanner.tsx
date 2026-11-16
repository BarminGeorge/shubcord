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
      <span>Нет связи. Новые сообщения отправятся, когда она появится.</span>
    </div>
  );
}

export { OfflineBanner };
