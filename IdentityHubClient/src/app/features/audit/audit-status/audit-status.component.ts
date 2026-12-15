import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { AuditStatus } from '../../../core/models/audit.models';
import { PermissionNames } from '../../../core/models/role.models';
import { AuditService } from '../../../core/services/audit.service';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';

type AuditHealthState = 'verified' | 'warning' | 'broken' | 'unverified';

const KNOWN_REASONS = new Set([
  'hash_mismatch',
  'previous_hash_mismatch',
  'sequence_gap',
  'unknown_key',
]);

const STATE_CLASSES: Readonly<Record<AuditHealthState, string>> = {
  verified:
    'bg-emerald-50 text-emerald-800 ring-emerald-200 dark:bg-emerald-950/40 dark:text-emerald-200 dark:ring-emerald-900',
  warning:
    'bg-amber-50 text-amber-800 ring-amber-200 dark:bg-amber-950/40 dark:text-amber-200 dark:ring-amber-900',
  broken:
    'bg-red-50 text-red-800 ring-red-200 dark:bg-red-950/40 dark:text-red-200 dark:ring-red-900',
  unverified:
    'bg-white text-slate-700 ring-slate-200 dark:bg-slate-900 dark:text-slate-300 dark:ring-slate-800',
};

@Component({
  selector: 'app-audit-status',
  imports: [TranslatePipe],
  templateUrl: './audit-status.component.html',
  styleUrl: './audit-status.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuditStatusComponent {
  private readonly service = inject(AuditService);
  private readonly permissions = inject(PermissionService);
  private readonly notifications = inject(NotificationService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  readonly verified = output<void>();

  protected readonly status = signal<AuditStatus | null>(null);
  protected readonly loading = signal(false);
  protected readonly verifying = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly canVerify = computed(() => this.permissions.can(PermissionNames.AuditVerify));

  protected readonly state = computed<AuditHealthState>(() => {
    const status = this.status();

    if (status?.integrity.verified === false) {
      return 'broken';
    }

    if (status && status.writeFailures > 0) {
      return 'warning';
    }

    return status?.integrity.verified ? 'verified' : 'unverified';
  });

  protected readonly stateClass = computed(() => STATE_CLASSES[this.state()]);

  protected readonly reasonKey = computed(() => {
    const reason = this.status()?.integrity.reason;
    return `audit.integrity.reason.${reason && KNOWN_REASONS.has(reason) ? reason : 'unknown'}`;
  });

  private readonly dateFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
        dateStyle: 'short',
        timeStyle: 'medium',
      }),
  );

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);

    this.service
      .status()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (status) => {
          this.error.set(null);
          this.status.set(status);
        },
        error: (error) => {
          this.status.set(null);
          this.error.set(getErrorMessage(error, this.translate));
        },
      });
  }

  protected verify(): void {
    if (this.verifying()) {
      return;
    }

    this.verifying.set(true);

    this.service
      .verify()
      .pipe(
        finalize(() => this.verifying.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => {
          if (result.verified) {
            this.notifications.success('audit.verify.success', { count: result.checked });
          } else {
            this.notifications.error('audit.verify.broken');
          }

          this.load();
          this.verified.emit();
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }
}
