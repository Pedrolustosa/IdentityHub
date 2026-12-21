import { Observable, map } from 'rxjs';
import { AuthService } from '../services/auth.service';

export function afterSessionSettled<T>(auth: AuthService, decide: () => T): T | Observable<T> {
  return auth.isSessionSettled() ? decide() : auth.whenSessionSettled().pipe(map(decide));
}
