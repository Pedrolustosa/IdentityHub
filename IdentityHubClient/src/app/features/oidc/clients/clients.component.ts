import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { OidcClient, OidcClientDetail, OidcClientSecretResponse } from '../../../core/models/oidc.models';
import { PermissionNames } from '../../../core/models/role.models';
import { OidcClientService } from '../../../core/services/oidc-client.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { ClientFormDialogComponent } from '../client-form-dialog/client-form-dialog.component';
import { ClientSecretDialogComponent } from '../client-secret-dialog/client-secret-dialog.component';

type FormTarget = { mode: 'create' } | { mode: 'edit'; client: OidcClient };

interface RevealedSecret {
  clientId: string;
  secret: string;
}

@Component({
  selector: 'app-oidc-clients',
  imports: [TranslatePipe, ConfirmDialogComponent, ClientFormDialogComponent, ClientSecretDialogComponent],
  templateUrl: './clients.component.html',
  styleUrl: './clients.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OidcClientsComponent {
  private readonly service = inject(OidcClientService);
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly clients = signal<OidcClient[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly success = signal<string | null>(null);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly detail = signal<OidcClientDetail | null>(null);
  protected readonly detailLoading = signal(false);
  protected readonly formTarget = signal<FormTarget | null>(null);
  protected readonly revealedSecret = signal<RevealedSecret | null>(null);
  protected readonly rotateTarget = signal<OidcClient | null>(null);
  protected readonly deleteTarget = signal<OidcClient | null>(null);
  protected readonly busy = signal(false);
  protected readonly copiedField = signal<string | null>(null);

  protected readonly canManage = computed(
    () => this.permissions.loaded() && this.permissions.can(PermissionNames.OidcClientsManage),
  );

  protected readonly editTarget = computed(() => {
    const target = this.formTarget();
    return target?.mode === 'edit' ? target.client : null;
  });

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
        next: (clients) => {
          this.clients.set(clients);

          const selected = this.selectedId();

          if (selected && !clients.some((client) => client.id === selected)) {
            this.selectedId.set(null);
            this.detail.set(null);
          }
        },
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected select(client: OidcClient): void {
    this.selectedId.set(client.id);
    this.detail.set(null);
    this.detailLoading.set(true);

    this.service
      .get(client.id)
      .pipe(
        finalize(() => this.detailLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (detail) => {
          if (this.selectedId() === detail.client.id) {
            this.detail.set(detail);
          }
        },
        error: (error) => this.actionError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected openCreate(): void {
    this.clearMessages();
    this.formTarget.set({ mode: 'create' });
  }

  protected openEdit(client: OidcClient): void {
    this.clearMessages();
    this.formTarget.set({ mode: 'edit', client });
  }

  protected closeForm(): void {
    this.formTarget.set(null);
  }

  protected onSaved(response: OidcClientSecretResponse): void {
    const created = this.formTarget()?.mode === 'create';
    this.formTarget.set(null);
    this.success.set(created ? 'oidc.clients.messages.created' : 'oidc.clients.messages.updated');

    if (response.secret) {
      this.revealedSecret.set({ clientId: response.client.clientId, secret: response.secret });
    }

    this.load();
    this.select(response.client);
  }

  protected closeSecret(): void {
    this.revealedSecret.set(null);
  }

  protected openRotate(client: OidcClient): void {
    this.clearMessages();
    this.rotateTarget.set(client);
  }

  protected closeRotate(): void {
    if (!this.busy()) {
      this.rotateTarget.set(null);
    }
  }

  protected confirmRotate(): void {
    const target = this.rotateTarget();

    if (!target || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.service
      .rotateSecret(target.id)
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.rotateTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.secret) {
            this.revealedSecret.set({ clientId: response.client.clientId, secret: response.secret });
          }

          this.success.set('oidc.clients.messages.rotated');
        },
        error: (error) => this.actionError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected openDelete(client: OidcClient): void {
    this.clearMessages();
    this.deleteTarget.set(client);
  }

  protected closeDelete(): void {
    if (!this.busy()) {
      this.deleteTarget.set(null);
    }
  }

  protected confirmDelete(): void {
    const target = this.deleteTarget();

    if (!target || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.service
      .remove(target.id)
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.deleteTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          if (this.selectedId() === target.id) {
            this.selectedId.set(null);
            this.detail.set(null);
          }

          this.success.set('oidc.clients.messages.deleted');
          this.load();
        },
        error: (error) => this.actionError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected async copy(field: string, value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      this.copiedField.set(field);
    } catch {
      this.copiedField.set(null);
    }
  }

  private clearMessages(): void {
    this.success.set(null);
    this.actionError.set(null);
  }
}
