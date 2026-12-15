import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

export const passwordChangeGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.mustChangePassword()
    ? router.createUrlTree(['/change-password'], { queryParams: { returnUrl: state.url } })
    : true;
};
