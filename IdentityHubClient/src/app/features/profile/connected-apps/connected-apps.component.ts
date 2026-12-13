import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { OidcAuthorization } from '../../../core/models/oidc.models';
import { NotificationService } from '../../../core/services/notification.service';
import { OidcAuthorizationService } from '../../../core/services/oidc-authorization.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';

@Component({
  selector: 'app-connected-apps',
  imports: [TranslatePipe, DatePipe, ConfirmDialogComponent],
  templateUrl: './connected-apps.component.html',
  styleUrl: './connected-apps.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConnectedAppsComponent {
  private readonly service = inject(OidcAuthorizationService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly authorizations = signal<OidcAuthorization[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly revokeTarget = signal<OidcAuthorization | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);

    this.service
      .list()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (authorizations) => this.authorizations.set(authorizations),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected openRevoke(authorization: OidcAuthorization): void {
    this.revokeTarget.set(authorization);
  }

  protected closeRevoke(): void {
    if (!this.busy()) {
      this.revokeTarget.set(null);
    }
  }

  protected confirmRevoke(): void {
    const target = this.revokeTarget();

    if (!target || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.service
      .revoke(target.id)
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.revokeTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.authorizations.update((items) => items.filter((item) => item.id !== target.id));
          this.notifications.success('toast.appAccessRevoked');
        },
        error: (error) => this.notifications.fromError(error),
      });
  }
}
