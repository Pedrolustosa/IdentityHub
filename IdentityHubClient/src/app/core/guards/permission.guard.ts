import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { Permission } from '../models/role.models';
import { AuthService } from '../services/auth.service';
import { PermissionService } from '../services/permission.service';

export function permissionGuard(permission: Permission): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const permissions = inject(PermissionService);
    const router = inject(Router);
    const fallback = router.createUrlTree(['/profile']);
    const settled$ = auth.isSessionSettled() ? of(undefined) : auth.whenSessionSettled();

    return settled$.pipe(
      switchMap(() => permissions.ensureLoaded()),
      map(() => (permissions.can(permission) ? true : fallback)),
      catchError(() => of(fallback)),
    );
  };
}
