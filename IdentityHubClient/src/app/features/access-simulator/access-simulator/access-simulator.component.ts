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
import { finalize, forkJoin } from 'rxjs';
import { PermissionGroup, PermissionNames, Role } from '../../../core/models/role.models';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { HoldersTabComponent } from '../holders-tab/holders-tab.component';
import { UserAccessTabComponent } from '../user-access-tab/user-access-tab.component';
import { WhatIfTabComponent } from '../what-if-tab/what-if-tab.component';

type AccessTab = 'user' | 'holders' | 'whatIf';

@Component({
  selector: 'app-access-simulator',
  imports: [TranslatePipe, UserAccessTabComponent, HoldersTabComponent, WhatIfTabComponent],
  templateUrl: './access-simulator.component.html',
  styleUrl: './access-simulator.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessSimulatorComponent {
  private readonly roleService = inject(RoleService);
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly tabs: AccessTab[] = ['user', 'holders', 'whatIf'];
  protected readonly active = signal<AccessTab>('user');
  protected readonly roles = signal<Role[]>([]);
  protected readonly groups = signal<PermissionGroup[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly canSearchUsers = computed(() =>
    this.permissions.can(PermissionNames.UsersRead),
  );
  protected readonly canReadRoles = computed(() => this.permissions.can(PermissionNames.RolesRead));

  constructor() {
    if (this.canReadRoles()) {
      this.load();
    }
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);

    forkJoin({ roles: this.roleService.list(), groups: this.roleService.permissions() })
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ roles, groups }) => {
          this.roles.set(roles);
          this.groups.set(groups);
        },
        error: (error: unknown) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected select(tab: AccessTab): void {
    this.active.set(tab);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const index = this.tabs.indexOf(this.active());
    let next = index;

    switch (event.key) {
      case 'ArrowRight':
        next = (index + 1) % this.tabs.length;
        break;
      case 'ArrowLeft':
        next = (index - 1 + this.tabs.length) % this.tabs.length;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = this.tabs.length - 1;
        break;
      default:
        return;
    }

    event.preventDefault();
    this.active.set(this.tabs[next]);

    const list = event.currentTarget as HTMLElement;
    list.querySelector<HTMLButtonElement>(`#access-tab-${this.tabs[next]}`)?.focus();
  }
}
