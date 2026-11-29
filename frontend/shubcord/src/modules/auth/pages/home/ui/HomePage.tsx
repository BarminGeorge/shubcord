import type { ReactElement } from 'react';

import { useAuthStore } from '../../../model/auth-store';
import { AuthScreen } from '../../../ui/AuthScreen';
import { SignedInScreen } from '../../../ui/SignedInScreen';

function HomePage(): ReactElement {
  const status = useAuthStore((state) => state.status);

  return status === 'authenticated' ? <SignedInScreen /> : <AuthScreen />;
}

export { HomePage };
