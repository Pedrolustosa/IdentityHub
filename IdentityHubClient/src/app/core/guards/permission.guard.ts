import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { Permission } from '../models/role.models';
import { PermissionService } from '../services/permission.service';

export function permissionGuard(permission: Permission): CanActivateFn {
  return () => {
    const permissions = inject(PermissionService);
    const router = inject(Router);
    const fallback = router.createUrlTree(['/profile']);

    return permissions.ensureLoaded().pipe(
      map(() => (permissions.can(permission) ? true : fallback)),
      catchError(() => of(fallback)),
    );
  };
}
