import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { OidcKeys } from '../../../core/models/oidc.models';
import { PermissionNames } from '../../../core/models/role.models';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OidcKeyService } from '../../../core/services/oidc-key.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';

@Component({
  selector: 'app-oidc-keys-panel',
  imports: [TranslatePipe, ConfirmDialogComponent],
  templateUrl: './keys-panel.component.html',
  styleUrl: './keys-panel.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OidcKeysPanelComponent {
  private readonly service = inject(OidcKeyService);
  private readonly permissions = inject(PermissionService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly data = signal<OidcKeys | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly confirming = signal(false);
  protected readonly busy = signal(false);

  protected readonly canRotate = computed(
    () => this.permissions.loaded() && this.permissions.can(PermissionNames.OidcClientsManage),
  );

  private readonly dateFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
        dateStyle: 'medium',
        timeStyle: 'short',
      }),
  );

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
        next: (data) => this.data.set(data),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected openRotate(): void {
    this.confirming.set(true);
  }

  protected closeRotate(): void {
    this.confirming.set(false);
  }

  protected rotate(): void {
    if (this.busy()) {
      return;
    }

    this.busy.set(true);

    this.service
      .rotate()
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.confirming.set(false);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (data) => {
          this.data.set(data);
          this.notifications.success('toast.oidcKeysRotated');
        },
        error: (error) => this.notifications.fromError(error),
      });
  }
}
