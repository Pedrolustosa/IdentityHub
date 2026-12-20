import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { Session, UNKNOWN_DEVICE } from '../../../core/models/session.models';
import { AdminOperationsService } from '../../../core/services/admin-operations.service';
import { AuthService } from '../../../core/services/auth.service';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { SessionService } from '../../../core/services/session.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { RevokeAllDialogComponent } from '../revoke-all-dialog/revoke-all-dialog.component';

type ConfirmTarget = { kind: 'one'; session: Session } | { kind: 'others' };

const MOBILE_SYSTEMS = /android|ios/i;

@Component({
  selector: 'app-sessions',
  imports: [TranslatePipe, ConfirmDialogComponent, RevokeAllDialogComponent],
  templateUrl: './sessions.component.html',
  styleUrl: './sessions.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SessionsComponent {
  private readonly sessionService = inject(SessionService);
  private readonly adminOperations = inject(AdminOperationsService);
  private readonly auth = inject(AuthService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);

  protected readonly sessions = signal<Session[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly confirmTarget = signal<ConfirmTarget | null>(null);
  protected readonly busy = signal(false);
  protected readonly revokingAll = signal(false);
  protected readonly isAdmin = inject(PermissionService).isAdmin;

  protected readonly hasOthers = computed(() =>
    this.sessions().some((session) => !session.isCurrent),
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

    this.sessionService
      .list()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (sessions) => this.sessions.set(sessions),
        error: (error) => {
          this.sessions.set([]);
          this.error.set(getErrorMessage(error, this.translate));
        },
      });
  }

  protected formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected isUnknownDevice(session: Session): boolean {
    return session.deviceName === UNKNOWN_DEVICE;
  }

  protected isMobile(session: Session): boolean {
    return MOBILE_SYSTEMS.test(session.deviceName);
  }

  protected deviceLabel(session: Session): string {
    return this.isUnknownDevice(session)
      ? this.translate.instant('sessions.unknownDevice')
      : session.deviceName;
  }

  protected askRevoke(session: Session): void {
    this.confirmTarget.set({ kind: 'one', session });
  }

  protected askRevokeOthers(): void {
    this.confirmTarget.set({ kind: 'others' });
  }

  protected cancelConfirm(): void {
    this.confirmTarget.set(null);
  }

  protected confirm(): void {
    const target = this.confirmTarget();

    if (!target) {
      return;
    }

    const request =
      target.kind === 'one'
        ? this.sessionService.revoke(target.session.sessionId)
        : this.sessionService.revokeOthers();

    this.busy.set(true);

    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        this.confirmTarget.set(null);
        this.notifications.success(
          target.kind === 'one' ? 'toast.sessionRevoked' : 'toast.otherSessionsRevoked',
        );
        this.load();
      },
      error: (error) => {
        this.confirmTarget.set(null);
        this.notifications.fromError(error);
        this.load();
      },
    });
  }

  protected openRevokeAll(): void {
    this.revokingAll.set(true);
  }

  protected closeRevokeAll(): void {
    this.revokingAll.set(false);
  }

  protected revokeAll(keepCurrentSession: boolean): void {
    this.busy.set(true);

    this.adminOperations
      .revokeAllSessions(keepCurrentSession)
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.revokingAll.set(false);
        }),
      )
      .subscribe({
        next: () => {
          this.notifications.success('toast.allSessionsRevoked');

          if (keepCurrentSession) {
            this.load();
          } else {
            this.auth.clearSession();
          }
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected logout(): void {
    this.auth.logout();
    this.notifications.success('toast.loggedOut');
  }
}
