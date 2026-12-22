import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { NotificationService } from '../services/notification.service';

export const registrationOpenGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const notifications = inject(NotificationService);

  return auth.registrationOptions().pipe(
    map((options) => {
      if (options.open) {
        return true;
      }

      notifications.error('errors.registrationClosed');
      return router.createUrlTree(['/login']);
    }),
    catchError(() => of(true)),
  );
};
