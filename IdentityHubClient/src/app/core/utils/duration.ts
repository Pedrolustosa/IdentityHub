import { TranslateService } from '@ngx-translate/core';

const MINUTE = 60;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

export function remainingSeconds(expiresAt: string | null | undefined, now: number): number {
  if (!expiresAt) {
    return 0;
  }

  return Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000));
}

export function formatRemaining(totalSeconds: number, translate: TranslateService): string {
  const seconds = Math.max(0, Math.floor(totalSeconds));

  if (seconds >= DAY) {
    return translate.instant('accessRequests.duration.daysHours', {
      days: Math.floor(seconds / DAY),
      hours: Math.floor((seconds % DAY) / HOUR),
    });
  }

  if (seconds >= HOUR) {
    return translate.instant('accessRequests.duration.hoursMinutes', {
      hours: Math.floor(seconds / HOUR),
      minutes: Math.floor((seconds % HOUR) / MINUTE),
    });
  }

  if (seconds >= MINUTE) {
    return translate.instant('accessRequests.duration.minutesSeconds', {
      minutes: Math.floor(seconds / MINUTE),
      seconds: seconds % MINUTE,
    });
  }

  return translate.instant('accessRequests.duration.seconds', { seconds });
}

export function formatElapsed(since: string, now: number, translate: TranslateService): string {
  const seconds = Math.max(0, Math.floor((now - Date.parse(since)) / 1000));

  if (seconds < MINUTE) {
    return translate.instant('accessRequests.duration.justNow');
  }

  return translate.instant('accessRequests.duration.ago', {
    duration: formatRemaining(seconds, translate),
  });
}

export function formatHours(hours: number, translate: TranslateService): string {
  return translate.instant('accessRequests.duration.hours', { count: hours });
}
