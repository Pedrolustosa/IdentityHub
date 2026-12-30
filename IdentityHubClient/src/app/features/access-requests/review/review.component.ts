import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { EMPTY, Subject, catchError, debounceTime, finalize, switchMap } from 'rxjs';
import {
  ACCESS_REQUEST_NOTE_MAX,
  AccessRequest,
  AccessRequestStatus,
  AccessRequestStatusFilter,
} from '../../../core/models/access-request.models';
import { PermissionNames } from '../../../core/models/role.models';
import { AccessRequestService } from '../../../core/services/access-request.service';
import { AuthService } from '../../../core/services/auth.service';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import {
  formatElapsed,
  formatHours,
  formatRemaining,
  remainingSeconds,
} from '../../../core/utils/duration';
import { ApproveDialogComponent } from '../approve-dialog/approve-dialog.component';
import { DenyDialogComponent } from '../deny-dialog/deny-dialog.component';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

type ReviewTab = Extract<AccessRequestStatusFilter, 'Pending' | 'Active' | 'History'>;

const TABS: readonly ReviewTab[] = ['Pending', 'Active', 'History'];
const PAGE_SIZE = 10;

const STATUS_CLASSES: Record<AccessRequestStatus, string> = {
  Pending: 'bg-amber-50 dark:bg-amber-950/40 text-amber-800 dark:text-amber-300',
  Approved: 'bg-emerald-50 dark:bg-emerald-950/40 text-emerald-700 dark:text-emerald-300',
  Denied: 'bg-red-50 dark:bg-red-950/40 text-red-700 dark:text-red-300',
  Cancelled: 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400',
  Expired: 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400',
  Revoked: 'bg-red-50 dark:bg-red-950/40 text-red-700 dark:text-red-300',
};

@Component({
  selector: 'app-access-review',
  imports: [DialogFocusDirective, TranslatePipe, ApproveDialogComponent, DenyDialogComponent],
  templateUrl: './review.component.html',
  styleUrl: './review.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessReviewComponent {
  private readonly service = inject(AccessRequestService);
  private readonly permissions = inject(PermissionService);
  private readonly auth = inject(AuthService);
  private readonly notifications = inject(NotificationService);
  private readonly translate = inject(TranslateService);
  private readonly language = inject(LanguageService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly search$ = new Subject<string>();
  private readonly reload$ = new Subject<void>();

  protected readonly tabs = TABS;
  protected readonly noteMax = ACCESS_REQUEST_NOTE_MAX;

  protected readonly tab = signal<ReviewTab>('Pending');
  protected readonly searchText = signal('');
  private readonly search = signal('');
  protected readonly roleId = signal<string | null>(null);
  protected readonly page = signal(1);
  protected readonly totalPages = signal(1);
  protected readonly totalCount = signal(0);
  protected readonly requests = signal<AccessRequest[]>([]);
  protected readonly knownRoles = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly approveTarget = signal<AccessRequest | null>(null);
  protected readonly denyTarget = signal<AccessRequest | null>(null);
  protected readonly revokeTarget = signal<AccessRequest | null>(null);
  protected readonly revokeNote = signal('');
  protected readonly revoking = signal(false);

  protected readonly roleOptions = computed(() =>
    [...this.knownRoles().entries()]
      .map(([id, name]) => ({ id, name }))
      .sort((a, b) => a.name.localeCompare(b.name)),
  );

  private readonly dateFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
        dateStyle: 'short',
        timeStyle: 'short',
      }),
  );

  protected readonly items = computed(() => {
    this.language.current();
    const now = this.permissions.now();
    const currentUserId = this.auth.currentUser()?.id ?? null;

    return this.requests().map((request) => {
      const seconds = request.isActive ? remainingSeconds(request.grantExpiresAt, now) : 0;
      const own = request.requesterId === currentUserId;

      return {
        request,
        own,
        canDecide: !own && request.status === 'Pending',
        canRevoke: !own && request.isActive && seconds > 0,
        statusClass: STATUS_CLASSES[request.status],
        requested: formatHours(request.requestedHours, this.translate),
        granted: request.grantedHours ? formatHours(request.grantedHours, this.translate) : null,
        waiting:
          request.status === 'Pending'
            ? formatElapsed(request.createdAt, now, this.translate)
            : null,
        remaining: seconds > 0 ? formatRemaining(seconds, this.translate) : null,
        createdAt: this.formatDate(request.createdAt),
        decidedAt: request.decidedAt ? this.formatDate(request.decidedAt) : null,
        expiresAt: request.grantExpiresAt ? this.formatDate(request.grantExpiresAt) : null,
        endedAt: request.endedAt ? this.formatDate(request.endedAt) : null,
      };
    });
  });

  constructor() {
    effect(() => {
      if (this.permissions.loaded() && !this.permissions.can(PermissionNames.AccessReview)) {
        this.router.navigate(['/profile']);
      }
    });

    this.search$.pipe(debounceTime(400), takeUntilDestroyed()).subscribe((search) => {
      if (search === this.search()) {
        return;
      }

      this.search.set(search);
      this.page.set(1);
      this.load();
    });

    this.reload$
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          this.error.set(null);

          return this.service
            .list({
              status: this.tab(),
              search: this.search(),
              roleId: this.roleId(),
              page: this.page(),
              pageSize: PAGE_SIZE,
            })
            .pipe(
              catchError((error) => {
                this.error.set(getErrorMessage(error, this.translate));
                return EMPTY;
              }),
              finalize(() => this.loading.set(false)),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((response) => {
        const totalPages = Math.max(1, response.totalPages);

        if (this.page() > totalPages) {
          this.page.set(totalPages);
          this.load();
          return;
        }

        this.requests.set(response.items);
        this.totalPages.set(totalPages);
        this.totalCount.set(response.totalCount);
        this.rememberRoles(response.items);
      });

    this.load();
  }

  protected load(): void {
    this.reload$.next();
  }

  protected selectTab(tab: ReviewTab): void {
    if (tab === this.tab()) {
      return;
    }

    this.tab.set(tab);
    this.page.set(1);
    this.load();
  }

  protected onSearch(value: string): void {
    this.searchText.set(value);
    this.search$.next(value.trim());
  }

  protected onRoleChange(value: string): void {
    this.roleId.set(value || null);
    this.page.set(1);
    this.load();
  }

  protected goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) {
      return;
    }

    this.page.set(page);
    this.load();
  }

  protected openApprove(request: AccessRequest): void {
    this.approveTarget.set(request);
  }

  protected openDeny(request: AccessRequest): void {
    this.denyTarget.set(request);
  }

  protected onApproved(): void {
    this.approveTarget.set(null);
    this.notifications.success('toast.accessApproved');
    this.afterDecision();
  }

  protected onDenied(): void {
    this.denyTarget.set(null);
    this.notifications.success('toast.accessDenied');
    this.afterDecision();
  }

  protected openRevoke(request: AccessRequest): void {
    this.revokeNote.set('');
    this.revokeTarget.set(request);
  }

  protected closeRevoke(): void {
    if (!this.revoking()) {
      this.revokeTarget.set(null);
    }
  }

  protected confirmRevoke(): void {
    const request = this.revokeTarget();

    if (!request) {
      return;
    }

    this.revoking.set(true);

    this.service
      .revoke(request.id, this.revokeNote().trim() || null)
      .pipe(
        finalize(() => {
          this.revoking.set(false);
          this.revokeTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.notifications.success('toast.accessRevoked');
          this.afterDecision();
        },
        error: (error) => {
          this.notifications.fromError(error);
          this.load();
        },
      });
  }

  private afterDecision(): void {
    this.load();
    this.service.refreshPendingCount();
  }

  private rememberRoles(requests: readonly AccessRequest[]): void {
    const known = this.knownRoles();

    if (requests.every((request) => known.get(request.roleId) === request.roleName)) {
      return;
    }

    const next = new Map(known);

    for (const request of requests) {
      next.set(request.roleId, request.roleName);
    }

    this.knownRoles.set(next);
  }

  private formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }
}
