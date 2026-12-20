import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Subject, catchError, finalize, of, switchMap } from 'rxjs';
import {
  DASHBOARD_PERIODS,
  DashboardPeriod,
  DashboardResponse,
  DashboardSummary,
} from '../../../core/models/dashboard.models';
import { DashboardService } from '../../../core/services/dashboard.service';
import { LanguageService } from '../../../core/services/language.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import {
  BarChartComponent,
  BarChartGroup,
} from '../../../shared/charts/bar-chart/bar-chart.component';
import {
  DonutChartComponent,
  DonutChartSegment,
} from '../../../shared/charts/donut-chart/donut-chart.component';
import { HealthCardComponent } from '../health-card/health-card.component';

type SummaryKey = keyof DashboardSummary;

interface SummaryCard {
  key: SummaryKey;
  value: string;
}

const SUMMARY_KEYS: SummaryKey[] = [
  'totalUsers',
  'activeUsers',
  'inactiveUsers',
  'newUsersInPeriod',
  'twoFactorEnabledPercent',
  'activeSessions',
  'activeApiKeys',
  'pendingAccessRequests',
  'activeTemporaryGrants',
];

const ROLE_COLORS: Record<string, string> = {
  Admin: '#4f46e5',
  User: '#0d9488',
};

const UNKNOWN_EMAIL = 'unknown';

const RELATIVE_UNITS: [Intl.RelativeTimeFormatUnit, number][] = [
  ['year', 365 * 24 * 3600],
  ['month', 30 * 24 * 3600],
  ['day', 24 * 3600],
  ['hour', 3600],
  ['minute', 60],
  ['second', 1],
];

@Component({
  selector: 'app-dashboard',
  imports: [TranslatePipe, BarChartComponent, DonutChartComponent, HealthCardComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardComponent {
  private readonly service = inject(DashboardService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);

  private readonly reload$ = new Subject<void>();

  protected readonly isAdmin = inject(PermissionService).isAdmin;
  protected readonly periods = DASHBOARD_PERIODS;
  protected readonly successColor = '#4f46e5';
  protected readonly failureColor = '#e11d48';
  protected readonly unknownEmail = UNKNOWN_EMAIL;

  protected readonly days = signal<DashboardPeriod>(7);
  protected readonly data = signal<DashboardResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly locale = computed(() =>
    this.language.current() === 'pt' ? 'pt-BR' : 'en-US',
  );

  private readonly numberFormat = computed(() => new Intl.NumberFormat(this.locale()));
  private readonly percentFormat = computed(
    () =>
      new Intl.NumberFormat(this.locale(), { minimumFractionDigits: 1, maximumFractionDigits: 1 }),
  );
  private readonly timeFormat = computed(
    () => new Intl.DateTimeFormat(this.locale(), { hour: '2-digit', minute: '2-digit' }),
  );
  private readonly dateTimeFormat = computed(
    () => new Intl.DateTimeFormat(this.locale(), { dateStyle: 'short', timeStyle: 'short' }),
  );
  private readonly shortDayFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.locale(), { day: '2-digit', month: '2-digit', timeZone: 'UTC' }),
  );
  private readonly longDayFormat = computed(
    () => new Intl.DateTimeFormat(this.locale(), { dateStyle: 'medium', timeZone: 'UTC' }),
  );
  private readonly relativeFormat = computed(
    () => new Intl.RelativeTimeFormat(this.locale(), { numeric: 'auto' }),
  );

  protected readonly cards = computed<SummaryCard[]>(() => {
    const summary = this.data()?.summary;

    if (!summary) {
      return [];
    }

    return SUMMARY_KEYS.flatMap((key) => {
      const value = summary[key];

      if (value === undefined || value === null) {
        return [];
      }

      const formatted =
        key === 'twoFactorEnabledPercent'
          ? `${this.percentFormat().format(value)}%`
          : this.numberFormat().format(value);

      return [{ key, value: formatted }];
    });
  });

  protected readonly dailyActivity = computed(() => this.data()?.dailyActivity);

  protected readonly barGroups = computed<BarChartGroup[]>(() =>
    (this.dailyActivity() ?? []).map((item) => {
      const date = new Date(`${item.date}T00:00:00Z`);

      return {
        label: this.shortDayFormat().format(date),
        tooltipLabel: this.longDayFormat().format(date),
        values: [item.loginSuccess, item.loginFailed],
      };
    }),
  );

  protected readonly activityTotals = computed(() =>
    (this.dailyActivity() ?? []).reduce(
      (totals, item) => ({
        success: totals.success + item.loginSuccess,
        failed: totals.failed + item.loginFailed,
        registrations: totals.registrations + item.registrations,
      }),
      { success: 0, failed: 0, registrations: 0 },
    ),
  );

  protected readonly hasActivity = computed(() => {
    const totals = this.activityTotals();
    return totals.success + totals.failed + totals.registrations > 0;
  });

  protected readonly roleSegments = computed<DonutChartSegment[]>(() => {
    this.language.current();

    return (this.data()?.usersByRole ?? []).map((item) => {
      const key = `roles.${item.role}`;
      const label: string = this.translate.instant(key);

      return {
        label: label === key ? item.role : label,
        value: item.count,
        color: ROLE_COLORS[item.role] ?? '#64748b',
      };
    });
  });

  protected readonly roleSummary = computed(() =>
    this.roleSegments()
      .map((item) => `${item.label}: ${this.numberFormat().format(item.value)}`)
      .join(', '),
  );

  protected readonly updatedAt = computed(() => {
    const generatedAt = this.data()?.generatedAt;
    return generatedAt ? this.timeFormat().format(new Date(generatedAt)) : null;
  });

  constructor() {
    this.reload$
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          this.error.set(null);

          return this.service.get(this.days()).pipe(
            catchError((error) => {
              this.error.set(getErrorMessage(error, this.translate));
              return of(null);
            }),
            finalize(() => this.loading.set(false)),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (result) {
          this.data.set(result);
        }
      });

    this.reload$.next();
  }

  protected selectPeriod(days: DashboardPeriod): void {
    if (days === this.days()) {
      return;
    }

    this.days.set(days);
    this.data.set(null);
    this.reload$.next();
  }

  protected refresh(): void {
    this.reload$.next();
  }

  protected formatNumber(value: number): string {
    return this.numberFormat().format(value);
  }

  protected formatDateTime(value: string): string {
    return this.dateTimeFormat().format(new Date(value));
  }

  protected formatRelative(value: string): string {
    const reference = this.data()?.generatedAt;
    const now = reference ? new Date(reference).getTime() : Date.now();
    const seconds = Math.round((new Date(value).getTime() - now) / 1000);

    for (const [unit, size] of RELATIVE_UNITS) {
      if (Math.abs(seconds) >= size || unit === 'second') {
        return this.relativeFormat().format(Math.round(seconds / size), unit);
      }
    }

    return this.relativeFormat().format(0, 'second');
  }
}
