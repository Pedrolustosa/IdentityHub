import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Subscription, finalize } from 'rxjs';
import { PermissionHolder } from '../../../core/models/access.models';
import { Permission, PermissionGroup } from '../../../core/models/role.models';
import { PagedResponse } from '../../../core/models/user-admin.models';
import { AccessService } from '../../../core/services/access.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { HolderSourceBadgeComponent } from './holder-source-badge.component';

@Component({
  selector: 'app-holders-tab',
  imports: [TranslatePipe, HolderSourceBadgeComponent],
  templateUrl: './holders-tab.component.html',
  styleUrl: './holders-tab.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HoldersTabComponent {
  private readonly access = inject(AccessService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private request?: Subscription;

  readonly groups = input.required<PermissionGroup[]>();

  protected readonly pageSize = 20;
  protected readonly permission = signal<Permission>('');
  protected readonly result = signal<PagedResponse<PermissionHolder> | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected onPermissionChange(event: Event): void {
    this.permission.set((event.target as HTMLSelectElement).value);
    this.result.set(null);
    this.load(1);
  }

  protected load(page: number): void {
    const permission = this.permission();
    this.request?.unsubscribe();
    this.error.set(null);

    if (!permission) {
      this.loading.set(false);
      return;
    }

    this.loading.set(true);

    this.request = this.access
      .holders(permission, page, this.pageSize)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => this.result.set(result),
        error: (error: unknown) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }
}
