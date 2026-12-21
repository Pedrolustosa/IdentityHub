import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';
import { afterSessionSettled } from './session-settled';

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return afterSessionSettled(auth, () =>
    auth.isAuthenticated() ? router.createUrlTree(['/profile']) : true,
  );
};
