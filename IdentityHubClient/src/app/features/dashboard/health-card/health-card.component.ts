import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { HealthReport, HealthStatus } from '../../../core/models/admin-operations.models';
import { AdminOperationsService } from '../../../core/services/admin-operations.service';
import { getErrorMessage } from '../../../core/utils/api-error';

const STATUS_COLORS: Record<HealthStatus, string> = {
  Healthy: 'bg-emerald-500',
  Degraded: 'bg-amber-500',
  Unhealthy: 'bg-red-600',
};

@Component({
  selector: 'app-health-card',
  imports: [TranslatePipe],
  templateUrl: './health-card.component.html',
  styleUrl: './health-card.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HealthCardComponent {
  private readonly service = inject(AdminOperationsService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly colors = STATUS_COLORS;
  protected readonly report = signal<HealthReport | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);

    this.service
      .health()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (report) => this.report.set(report),
        error: (error) => {
          this.report.set(null);
          this.error.set(getErrorMessage(error, this.translate));
        },
      });
  }
}
