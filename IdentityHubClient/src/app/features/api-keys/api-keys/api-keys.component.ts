import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { ApiKey } from '../../../core/models/api-key.models';
import { ApiKeyService } from '../../../core/services/api-key.service';
import { LanguageService } from '../../../core/services/language.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { environment } from '../../../../environments/environment';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { ApiKeyFormDialogComponent } from '../api-key-form-dialog/api-key-form-dialog.component';

const STATUS_CLASSES: Record<ApiKey['status'], string> = {
  Active: 'bg-emerald-50 text-emerald-700',
  Expired: 'bg-amber-50 text-amber-700',
  Revoked: 'bg-slate-100 text-slate-600',
};

const SCOPE_CLASSES: Record<ApiKey['scope'], string> = {
  ReadOnly: 'bg-sky-50 text-sky-700',
  FullAccess: 'bg-violet-50 text-violet-700',
};

@Component({
  selector: 'app-api-keys',
  imports: [TranslatePipe, ConfirmDialogComponent, ApiKeyFormDialogComponent],
  templateUrl: './api-keys.component.html',
  styleUrl: './api-keys.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ApiKeysComponent {
  private readonly apiKeyService = inject(ApiKeyService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);

  protected readonly keys = signal<ApiKey[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly success = signal<string | null>(null);
  protected readonly formOpen = signal(false);
  protected readonly revokeTarget = signal<ApiKey | null>(null);
  protected readonly busy = signal(false);

  protected readonly curlExample = `curl -H "X-Api-Key: ihk_xxxxxxxx" ${environment.apiUrl}/api/users/me`;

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

    this.apiKeyService
      .list()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (keys) => this.keys.set(keys),
        error: (error) => {
          this.keys.set([]);
          this.error.set(getErrorMessage(error, this.translate));
        },
      });
  }

  protected formatDate(value: string | null): string {
    return value ? this.dateFormat().format(new Date(value)) : '';
  }

  protected statusClass(key: ApiKey): string {
    return STATUS_CLASSES[key.status];
  }

  protected scopeClass(key: ApiKey): string {
    return SCOPE_CLASSES[key.scope];
  }

  protected openForm(): void {
    this.clearMessages();
    this.formOpen.set(true);
  }

  protected onCreated(): void {
    this.success.set('apiKeys.messages.created');
    this.load();
  }

  protected closeForm(): void {
    this.formOpen.set(false);
  }

  protected askRevoke(key: ApiKey): void {
    this.clearMessages();
    this.revokeTarget.set(key);
  }

  protected cancelRevoke(): void {
    this.revokeTarget.set(null);
  }

  protected confirmRevoke(): void {
    const target = this.revokeTarget();

    if (!target) {
      return;
    }

    this.busy.set(true);

    this.apiKeyService
      .revoke(target.id)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: () => {
          this.revokeTarget.set(null);
          this.success.set('apiKeys.messages.revoked');
          this.load();
        },
        error: (error) => {
          this.revokeTarget.set(null);
          this.actionError.set(getErrorMessage(error, this.translate));
          this.load();
        },
      });
  }

  private clearMessages(): void {
    this.success.set(null);
    this.actionError.set(null);
  }
}
