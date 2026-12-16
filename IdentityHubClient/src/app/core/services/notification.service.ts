import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { TranslateService } from '@ngx-translate/core';
import { IndividualConfig, ToastrService } from 'ngx-toastr';
import { take } from 'rxjs';
import { getErrorMessage, hasErrorCode } from '../utils/api-error';
import { isRefreshUnavailable } from '../utils/refresh-error';

type ToastType = 'success' | 'info' | 'warning' | 'error';
type TranslationParams = Record<string, unknown>;

const ERROR_CONFIG: Partial<IndividualConfig> = { disableTimeOut: false, timeOut: 6000 };

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly toastr = inject(ToastrService);
  private readonly translate = inject(TranslateService);

  success(key: string, params?: TranslationParams): void {
    this.show('success', key, params);
  }

  info(key: string, params?: TranslationParams): void {
    this.show('info', key, params);
  }

  warning(key: string, params?: TranslationParams): void {
    this.show('warning', key, params);
  }

  error(keyOrError: string | unknown, params?: TranslationParams): void {
    if (typeof keyOrError === 'string') {
      this.show('error', keyOrError, params);
      return;
    }

    this.fromError(keyOrError);
  }

  fromError(err: unknown, fallbackKey = 'toast.genericError'): void {
    if (!(err instanceof HttpErrorResponse)) {
      this.show('error', fallbackKey);
      return;
    }

    if (
      hasErrorCode(err, 'session_revoked') ||
      hasErrorCode(err, 'refresh_token_reused') ||
      isRefreshUnavailable(err)
    ) {
      return;
    }

    if (err.status === 0) {
      this.show('error', 'toast.networkError');
      return;
    }

    const message = getErrorMessage(err, this.translate);
    this.toastr.error(message || this.translate.instant(fallbackKey), undefined, ERROR_CONFIG);
  }

  private show(type: ToastType, key: string, params?: TranslationParams): void {
    this.translate
      .get(key, params)
      .pipe(take(1))
      .subscribe((message: string) => {
        if (type === 'error') {
          this.toastr.error(message, undefined, ERROR_CONFIG);
        } else {
          this.toastr[type](message);
        }
      });
  }
}
