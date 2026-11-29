import type { ReactElement } from 'react';
import { Navigate, RouterProvider, createBrowserRouter } from 'react-router';

import { CallbackPage, HomePage } from '~modules/auth';

const router = createBrowserRouter([
  {
    path: '/',
    element: <HomePage />,
  },
  {
    path: '/auth/callback',
    element: <CallbackPage />,
  },
  {
    path: '*',
    element: <Navigate to="/" replace />,
  },
]);

function RoutesProvider(): ReactElement {
  return <RouterProvider router={router} />;
}

export { RoutesProvider };
