import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { catchError, finalize, map, of } from 'rxjs';
import { PermissionNames } from '../../../core/models/role.models';
import { AuthService } from '../../../core/services/auth.service';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { hasErrorCode } from '../../../core/utils/api-error';
import { LoginBlock } from '../../../core/utils/login-block';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';

@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    TranslatePipe,
    LanguageSwitcherComponent,
    ThemeToggleComponent,
  ],
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly permissions = inject(PermissionService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notifications = inject(NotificationService);
  private readonly language = inject(LanguageService);

  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected readonly loading = signal(false);
  protected readonly unconfirmedEmail = signal<string | null>(null);
  protected readonly resending = signal(false);
  protected readonly registrationOpen = signal(false);
  protected readonly block = new LoginBlock(this.form, inject(DestroyRef));

  constructor() {
    this.auth
      .registrationOptions()
      .pipe(
        map((options) => options.open),
        catchError(() => of(false)),
        takeUntilDestroyed(),
      )
      .subscribe((open) => this.registrationOpen.set(open));
  }

  ngOnInit(): void {
    const query = this.route.snapshot.queryParamMap;

    if (query.has('sessionCompromised')) {
      this.notifications.error('errors.sessionCompromised');
    } else if (query.has('challengeExpired')) {
      this.notifications.warning('toast.challengeExpired');
    } else if (query.has('passwordReset')) {
      this.notifications.success('toast.passwordReset');
    } else if (query.has('passwordChanged')) {
      this.notifications.success('changePassword.success');
    } else if (query.has('registered')) {
      this.notifications.success('toast.registered');
    } else {
      return;
    }

    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        registered: null,
        passwordReset: null,
        passwordChanged: null,
        challengeExpired: null,
        sessionCompromised: null,
      },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  protected submit(): void {
    if (this.block.minutes() !== null) {
      return;
    }

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.unconfirmedEmail.set(null);

    this.auth
      .login(this.form.getRawValue())
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (response) => {
          const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');

          if (response.requiresTwoFactor) {
            void this.router.navigate(['/login/two-factor'], {
              queryParams:
                returnUrl?.startsWith('/') && !returnUrl.startsWith('//') ? { returnUrl } : {},
            });
            return;
          }

          this.redirectAfterLogin(returnUrl);
        },
        error: (error) => {
          if (hasErrorCode(error, 'email_not_confirmed')) {
            this.unconfirmedEmail.set(this.form.getRawValue().email);
            return;
          }

          if (this.block.handle(error)) {
            return;
          }

          this.notifications.fromError(error);
        },
      });
  }

  protected resendConfirmation(): void {
    const email = this.unconfirmedEmail();

    if (!email || this.resending()) {
      return;
    }

    this.resending.set(true);

    this.auth
      .resendConfirmation(email, this.language.current())
      .pipe(finalize(() => this.resending.set(false)))
      .subscribe({
        next: () => this.notifications.success('auth.login.resendConfirmation.sent'),
        error: (error) => this.notifications.fromError(error),
      });
  }

  private redirectAfterLogin(returnUrl: string | null): void {
    if (returnUrl?.startsWith('/') && !returnUrl.startsWith('//')) {
      void this.router.navigateByUrl(returnUrl);
      return;
    }

    this.permissions.ensureLoaded().subscribe({
      next: () =>
        void this.router.navigateByUrl(
          this.permissions.can(PermissionNames.DashboardRead) ? '/dashboard' : '/profile',
        ),
      error: () => void this.router.navigateByUrl('/profile'),
    });
  }
}
