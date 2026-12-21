import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AppConfigService } from '../services/app-config.service';
import { AuthService } from '../services/auth.service';
import { NotificationService } from '../services/notification.service';
import { TokenStorageService } from '../services/token-storage.service';
import { hasErrorCode } from '../utils/api-error';
import { CORRELATION_HEADER, createCorrelationId } from '../utils/correlation-id';
import {
  createRefreshUnavailableError,
  isSessionEndingRefreshFailure,
} from '../utils/refresh-error';

const PUBLIC_ENDPOINTS =
  /\/api\/auth\/(login\/two-factor|login|register|registration-roles|registration-options|refresh-token|logout|forgot-password|reset-password|confirm-email|resend-confirmation)/;

export const CLIENT_HEADER = 'X-IdentityHub-Client';
export const CLIENT_HEADER_VALUE = 'web';

export const CREDENTIALED_AUTH_ENDPOINTS: readonly string[] = [
  '/api/auth/login',
  '/api/auth/login/two-factor',
  '/api/auth/refresh-token',
  '/api/auth/logout',
];

export function isCredentialedAuthEndpoint(url: string): boolean {
  const path = url.split(/[?#]/, 1)[0];

  return CREDENTIALED_AUTH_ENDPOINTS.some(
    (endpoint) => path === endpoint || path.endsWith(endpoint),
  );
}

function withToken(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const storage = inject(TokenStorageService);
  const config = inject(AppConfigService);
  const injector = inject(Injector);

  const isApiRequest = config.isApiRequest(request.url);
  const isProtected = isApiRequest && !PUBLIC_ENDPOINTS.test(request.url);
  const accessToken = storage.getAccessToken();
  const isCredentialed = isApiRequest && isCredentialedAuthEndpoint(request.url);

  const apiRequest = isApiRequest
    ? request.clone({
        setHeaders: {
          'ngsw-bypass': 'true',
          [CORRELATION_HEADER]: createCorrelationId(),
          ...(isCredentialed ? { [CLIENT_HEADER]: CLIENT_HEADER_VALUE } : {}),
        },
        ...(isCredentialed ? { withCredentials: true } : {}),
      })
    : request;
  const outgoing = isProtected && accessToken ? withToken(apiRequest, accessToken) : apiRequest;

  const handlePasswordChange = (error: HttpErrorResponse) => {
    if (isApiRequest && error.status === 403 && error.error?.code === 'password_change_required') {
      auth.requirePasswordChange();
    }

    return throwError(() => error);
  };

  const endRevokedSession = (rejectedToken: string | null) => {
    if (rejectedToken && storage.getAccessToken() === rejectedToken) {
      auth.clearSession();
      injector.get(NotificationService).error('errors.sessionRevoked');
    }
  };

  return next(outgoing).pipe(
    catchError((error: HttpErrorResponse) => {
      if (isProtected && error.status === 401 && hasErrorCode(error, 'session_revoked')) {
        endRevokedSession(accessToken);
        return throwError(() => error);
      }

      if (error.status !== 401 || !isProtected || !accessToken) {
        return handlePasswordChange(error);
      }

      return auth.refreshToken(accessToken).pipe(
        catchError((refreshError) => {
          if (isSessionEndingRefreshFailure(refreshError)) {
            auth.clearSession(
              undefined,
              hasErrorCode(refreshError, 'refresh_token_reused') ? 'sessionCompromised' : undefined,
            );
            return throwError(() => refreshError);
          }

          injector.get(NotificationService).error('errors.sessionRefreshUnavailable');
          return throwError(() => createRefreshUnavailableError(refreshError));
        }),
        switchMap((response) =>
          next(withToken(apiRequest, response.accessToken)).pipe(
            catchError((retryError: HttpErrorResponse) => {
              if (retryError.status === 401 && hasErrorCode(retryError, 'session_revoked')) {
                endRevokedSession(response.accessToken);
              } else if (retryError.status === 401) {
                auth.clearSession();
              }

              return handlePasswordChange(retryError);
            }),
          ),
        ),
      );
    }),
  );
};
