import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { useTestEnvironment } from '../../../testing/test-base';
import { provideTestTranslate } from '../../../testing/test-translate';
import { formatElapsed, formatRemaining, remainingSeconds } from './duration';

const NOW = Date.parse('2030-01-01T00:00:00Z');

describe('duration', () => {
  useTestEnvironment();

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestTranslate()] }));

  it.each([
    ['2030-01-01T00:00:01.200Z', 2],
    ['2029-12-31T23:59:00Z', 0],
    [null, 0],
  ])('remainingSeconds_Until %s_Is %i', (expiresAt, expected) => {
    expect(remainingSeconds(expiresAt, NOW)).toBe(expected);
  });

  it.each([
    [45, 'seconds', { seconds: 45 }],
    [125, 'minutesSeconds', { minutes: 2, seconds: 5 }],
    [3_660, 'hoursMinutes', { hours: 1, minutes: 1 }],
    [90_000, 'daysHours', { days: 1, hours: 1 }],
  ])('formatRemaining_With %i seconds_Uses %s', (seconds, key, params) => {
    const translate = TestBed.inject(TranslateService);
    const instant = vi.spyOn(translate, 'instant');

    formatRemaining(seconds, translate);

    expect(instant).toHaveBeenCalledExactlyOnceWith(`accessRequests.duration.${key}`, params);
  });

  it('formatElapsed_WithLessThanAMinute_IsJustNow', () => {
    const translate = TestBed.inject(TranslateService);

    expect(formatElapsed('2029-12-31T23:59:30Z', NOW, translate)).toBe(
      'accessRequests.duration.justNow',
    );
  });
});
