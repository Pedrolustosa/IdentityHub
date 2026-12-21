import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';
import { afterSessionSettled } from './session-settled';

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return afterSessionSettled(auth, () =>
    auth.isAuthenticated()
      ? true
      : router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } }),
  );
};
