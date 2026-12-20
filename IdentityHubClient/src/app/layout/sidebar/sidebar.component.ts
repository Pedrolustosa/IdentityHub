import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  untracked,
} from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { Permission, PermissionNames } from '../../core/models/role.models';
import { AccessRequestService } from '../../core/services/access-request.service';
import { PermissionService } from '../../core/services/permission.service';

interface NavItem {
  labelKey: string;
  route: string;
  icon: string;
  permission?: Permission;
  exact?: boolean;
  showPendingBadge?: boolean;
}

const PENDING_POLL_MS = 60_000;

@Component({
  selector: 'app-sidebar',
  imports: [RouterLink, RouterLinkActive, TranslatePipe],
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SidebarComponent {
  readonly open = input.required<boolean>();
  readonly closed = output<void>();

  private readonly permissions = inject(PermissionService);
  private readonly accessRequests = inject(AccessRequestService);
  private readonly destroyRef = inject(DestroyRef);
  private pendingPoll: ReturnType<typeof setInterval> | null = null;

  protected readonly pendingTotal = this.accessRequests.pendingTotal;

  private readonly canReview = computed(
    () => this.permissions.loaded() && this.permissions.can(PermissionNames.AccessReview),
  );

  private readonly allItems: NavItem[] = [
    {
      labelKey: 'nav.dashboard',
      route: '/dashboard',
      icon: 'M3 13.125C3 12.504 3.504 12 4.125 12h2.25c.621 0 1.125.504 1.125 1.125v6.75C7.5 20.496 6.996 21 6.375 21h-2.25A1.125 1.125 0 0 1 3 19.875v-6.75ZM9.75 8.625c0-.621.504-1.125 1.125-1.125h2.25c.621 0 1.125.504 1.125 1.125v11.25c0 .621-.504 1.125-1.125 1.125h-2.25a1.125 1.125 0 0 1-1.125-1.125V8.625ZM16.5 4.125c0-.621.504-1.125 1.125-1.125h2.25C20.496 3 21 3.504 21 4.125v15.75c0 .621-.504 1.125-1.125 1.125h-2.25a1.125 1.125 0 0 1-1.125-1.125V4.125Z',
      permission: PermissionNames.DashboardRead,
    },
    {
      labelKey: 'nav.profile',
      route: '/profile',
      icon: 'M15.75 6a3.75 3.75 0 1 1-7.5 0 3.75 3.75 0 0 1 7.5 0ZM4.5 20.118a7.5 7.5 0 0 1 15 0A17.933 17.933 0 0 1 12 21.75c-2.676 0-5.216-.584-7.5-1.632Z',
    },
    {
      labelKey: 'nav.users',
      route: '/users',
      icon: 'M15 19.128a9.38 9.38 0 0 0 2.625.372 9.337 9.337 0 0 0 4.121-.952 4.125 4.125 0 0 0-7.533-2.493M15 19.128v-.003c0-1.113-.285-2.16-.786-3.07M15 19.128v.106A12.318 12.318 0 0 1 8.624 21c-2.331 0-4.512-.645-6.374-1.766l-.001-.109a6.375 6.375 0 0 1 11.964-3.07M12 6.375a3.375 3.375 0 1 1-6.75 0 3.375 3.375 0 0 1 6.75 0Zm8.25 2.25a2.625 2.625 0 1 1-5.25 0 2.625 2.625 0 0 1 5.25 0Z',
      permission: PermissionNames.UsersRead,
    },
    {
      labelKey: 'nav.roles',
      route: '/roles',
      icon: 'M9 12.75 11.25 15 15 9.75m-3-7.036A11.959 11.959 0 0 1 3.598 6 11.99 11.99 0 0 0 3 9.749c0 5.592 3.824 10.29 9 11.623 5.176-1.332 9-6.03 9-11.622 0-1.31-.21-2.571-.598-3.751h-.152c-3.196 0-6.1-1.248-8.25-3.285Z',
      permission: PermissionNames.RolesRead,
    },
    {
      labelKey: 'nav.sessions',
      route: '/sessions',
      icon: 'M10.5 1.5H8.25A2.25 2.25 0 0 0 6 3.75v16.5a2.25 2.25 0 0 0 2.25 2.25h7.5A2.25 2.25 0 0 0 18 20.25V3.75a2.25 2.25 0 0 0-2.25-2.25H13.5m-3 0V3h3V1.5m-3 0h3m-3 18.75h3',
    },
    {
      labelKey: 'nav.apiKeys',
      route: '/api-keys',
      icon: 'M15.75 5.25a3 3 0 0 1 3 3m3 0a6 6 0 0 1-7.029 5.912c-.563-.097-1.159.026-1.563.43L10.5 17.25H8.25v2.25H6v2.25H2.25v-2.818c0-.597.237-1.17.659-1.591l6.499-6.499c.404-.404.527-1 .43-1.563A6 6 0 1 1 21.75 8.25Z',
    },
    {
      labelKey: 'nav.accessRequests',
      route: '/access-requests',
      icon: 'M16.5 10.5V6.75a4.5 4.5 0 1 0-9 0v3.75m-.75 11.25h10.5a2.25 2.25 0 0 0 2.25-2.25v-6.75a2.25 2.25 0 0 0-2.25-2.25H6.75a2.25 2.25 0 0 0-2.25 2.25v6.75a2.25 2.25 0 0 0 2.25 2.25Z',
      exact: true,
    },
    {
      labelKey: 'nav.approvals',
      route: '/access-requests/review',
      icon: 'M9 12.75 11.25 15 15 9.75M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
      permission: PermissionNames.AccessReview,
      showPendingBadge: true,
    },
    {
      labelKey: 'nav.oidcClients',
      route: '/oidc/clients',
      icon: 'M13.19 8.688a4.5 4.5 0 0 1 1.242 7.244l-4.5 4.5a4.5 4.5 0 0 1-6.364-6.364l1.757-1.757m13.35-.622 1.757-1.757a4.5 4.5 0 0 0-6.364-6.364l-4.5 4.5a4.5 4.5 0 0 0 1.242 7.244',
      permission: PermissionNames.OidcClientsRead,
    },
    {
      labelKey: 'nav.accessSimulator',
      route: '/access-simulator',
      icon: 'M9.75 3.104v5.714a2.25 2.25 0 0 1-.659 1.591L5 14.5M9.75 3.104c-.251.023-.501.05-.75.082m.75-.082a24.301 24.301 0 0 1 4.5 0m0 0v5.714c0 .597.237 1.17.659 1.591L19.8 15.3M14.25 3.104c.251.023.501.05.75.082M19.8 15.3l-1.57.393A9.065 9.065 0 0 1 12 15a9.065 9.065 0 0 0-6.23-.693L5 14.5m14.8.8 1.402 1.402c1.232 1.232.65 3.318-1.067 3.611A48.309 48.309 0 0 1 12 21c-2.773 0-5.491-.235-8.135-.687-1.718-.293-2.3-2.379-1.067-3.61L5 14.5',
      permission: PermissionNames.AccessSimulate,
    },
    {
      labelKey: 'nav.audit',
      route: '/audit',
      icon: 'M9 12h3.75M9 15h3.75M9 18h3.75m3 .75H18a2.25 2.25 0 0 0 2.25-2.25V6.108c0-1.135-.845-2.098-1.976-2.192a48.424 48.424 0 0 0-1.123-.08m-5.801 0c-.065.21-.1.433-.1.664 0 .414.336.75.75.75h4.5a.75.75 0 0 0 .75-.75 2.25 2.25 0 0 0-.1-.664m-5.8 0A2.251 2.251 0 0 1 13.5 2.25H15c1.012 0 1.867.668 2.15 1.586m-5.8 0c-.376.023-.75.05-1.124.08C9.095 4.01 8.25 4.973 8.25 6.108V8.25m0 0H4.875c-.621 0-1.125.504-1.125 1.125v11.25c0 .621.504 1.125 1.125 1.125h9.75c.621 0 1.125-.504 1.125-1.125V9.375c0-.621-.504-1.125-1.125-1.125H8.25ZM6.75 12h.008v.008H6.75V12Zm0 3h.008v.008H6.75V15Zm0 3h.008v.008H6.75V18Z',
      permission: PermissionNames.AuditRead,
    },
    {
      labelKey: 'nav.assistant',
      route: '/assistant',
      icon: 'M9.813 15.904 9 18.75l-.813-2.846a4.5 4.5 0 0 0-3.09-3.09L2.25 12l2.846-.813a4.5 4.5 0 0 0 3.09-3.09L9 5.25l.813 2.846a4.5 4.5 0 0 0 3.09 3.09L15.75 12l-2.846.813a4.5 4.5 0 0 0-3.09 3.09ZM18.259 8.715 18 9.75l-.259-1.035a3.375 3.375 0 0 0-2.455-2.456L14.25 6l1.036-.259a3.375 3.375 0 0 0 2.455-2.456L18 2.25l.259 1.035a3.375 3.375 0 0 0 2.456 2.456L21.75 6l-1.035.259a3.375 3.375 0 0 0-2.456 2.456Z',
      permission: PermissionNames.AssistantUse,
    },
  ];

  protected readonly items = computed(() => {
    this.permissions.loaded();
    return this.allItems.filter(
      (item) => !item.permission || this.permissions.can(item.permission),
    );
  });

  constructor() {
    const onVisibilityChange = (): void => this.updatePendingPolling();

    document.addEventListener('visibilitychange', onVisibilityChange);

    effect(() => {
      this.canReview();
      untracked(() => this.updatePendingPolling());
    });

    this.destroyRef.onDestroy(() => {
      document.removeEventListener('visibilitychange', onVisibilityChange);
      this.stopPendingPolling();
    });
  }

  protected onNavigate(): void {
    if (window.innerWidth < 1024) {
      this.closed.emit();
    }
  }

  private updatePendingPolling(): void {
    if (!this.canReview()) {
      this.stopPendingPolling();
      this.pendingTotal.set(0);
      return;
    }

    if (document.visibilityState !== 'visible') {
      this.stopPendingPolling();
      return;
    }

    if (this.pendingPoll === null) {
      this.accessRequests.refreshPendingCount();
      this.pendingPoll = setInterval(
        () => this.accessRequests.refreshPendingCount(),
        PENDING_POLL_MS,
      );
    }
  }

  private stopPendingPolling(): void {
    if (this.pendingPoll !== null) {
      clearInterval(this.pendingPoll);
      this.pendingPoll = null;
    }
  }
}
