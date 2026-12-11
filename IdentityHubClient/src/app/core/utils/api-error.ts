import { HttpErrorResponse } from '@angular/common/http';
import { TranslateService } from '@ngx-translate/core';

export function getErrorMessage(error: unknown, translate: TranslateService): string {
  if (!(error instanceof HttpErrorResponse)) {
    return translate.instant('errors.generic');
  }

  const code: unknown = error.error?.code;

  if (typeof code === 'string') {
    const key = `errors.codes.${code}`;
    const message: string = translate.instant(key);

    if (message !== key) {
      return message;
    }
  }

  switch (error.status) {
    case 0:
      return translate.instant('errors.network');
    case 401:
      return translate.instant('errors.unauthorized');
    case 403:
      return translate.instant('errors.forbidden');
    case 404:
      return translate.instant('errors.notFound');
    case 409:
      return translate.instant('errors.conflict');
    case 429:
      return translate.instant('errors.tooManyRequests');
    case 400:
      return getValidationDetail(error) ?? translate.instant('errors.validation');
    default:
      return translate.instant('errors.generic');
  }
}

function getValidationDetail(error: HttpErrorResponse): string | null {
  const body = error.error;

  if (body?.errors && typeof body.errors === 'object') {
    const messages = (Object.values(body.errors) as string[][]).flat();

    if (messages.length > 0) {
      return messages.join(' ');
    }
  }

  return typeof body?.detail === 'string' ? body.detail : null;
}
