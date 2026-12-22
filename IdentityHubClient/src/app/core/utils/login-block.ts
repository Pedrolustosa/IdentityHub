import { HttpErrorResponse } from '@angular/common/http';
import { DestroyRef, Signal, signal } from '@angular/core';
import { hasErrorCode } from './api-error';

export const LOGIN_BLOCKED_CODE = 'login_temporarily_blocked';

const FALLBACK_SECONDS = 60;

interface Toggleable {
  disable(): void;
  enable(): void;
}

export function getLoginBlockSeconds(error: unknown): number | null {
  if (!(error instanceof HttpErrorResponse) || !hasErrorCode(error, LOGIN_BLOCKED_CODE)) {
    return null;
  }

  const seconds = Number(error.headers.get('Retry-After') ?? NaN);

  return Number.isFinite(seconds) && seconds > 0 ? Math.ceil(seconds) : FALLBACK_SECONDS;
}

export class LoginBlock {
  private readonly remaining = signal<number | null>(null);
  private timer: ReturnType<typeof setTimeout> | undefined;

  readonly minutes: Signal<number | null> = this.remaining.asReadonly();

  constructor(
    private readonly target: Toggleable,
    destroyRef: DestroyRef,
  ) {
    destroyRef.onDestroy(() => clearTimeout(this.timer));
  }

  handle(error: unknown): boolean {
    const seconds = getLoginBlockSeconds(error);

    if (seconds === null) {
      return false;
    }

    clearTimeout(this.timer);
    this.remaining.set(Math.max(1, Math.ceil(seconds / 60)));
    this.target.disable();
    this.timer = setTimeout(() => {
      this.remaining.set(null);
      this.target.enable();
    }, seconds * 1000);

    return true;
  }
}
