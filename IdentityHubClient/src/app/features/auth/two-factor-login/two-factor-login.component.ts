import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  signal,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { PermissionNames } from '../../../core/models/role.models';
import { AuthService } from '../../../core/services/auth.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { LoginBlock } from '../../../core/utils/login-block';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';

const CODE_PATTERN = /^\d{6}$/;
const RECOVERY_CODE_PATTERN = /^[A-Za-z0-9-]{4,32}$/;

@Component({
  selector: 'app-two-factor-login',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    TranslatePipe,
    LanguageSwitcherComponent,
    ThemeToggleComponent,
  ],
  templateUrl: './two-factor-login.component.html',
  styleUrl: './two-factor-login.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TwoFactorLoginComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly permissions = inject(PermissionService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notifications = inject(NotificationService);

  protected readonly useRecoveryCode = signal(false);
  protected readonly loading = signal(false);

  protected readonly form = this.fb.group({
    code: ['', [Validators.required, Validators.pattern(CODE_PATTERN)]],
    recoveryCode: ['', [Validators.required, Validators.pattern(RECOVERY_CODE_PATTERN)]],
  });

  protected readonly block = new LoginBlock(this.form, inject(DestroyRef));

  ngOnInit(): void {
    if (!this.auth.hasPendingChallenge()) {
      void this.router.navigate(['/login'], { replaceUrl: true });
    }
  }

  protected toggleMode(): void {
    this.useRecoveryCode.update((value) => !value);
    this.form.reset();
  }

  protected onCodeInput(value: string): void {
    const digits = value.replace(/\D/g, '').slice(0, 6);

    if (digits !== value) {
      this.form.controls.code.setValue(digits);
    }
  }

  protected backToLogin(): void {
    this.auth.clearChallenge();
  }

  protected submit(): void {
    if (this.block.minutes() !== null) {
      return;
    }

    const control = this.useRecoveryCode()
      ? this.form.controls.recoveryCode
      : this.form.controls.code;

    if (control.invalid) {
      control.markAsTouched();
      return;
    }

    const value = control.value.trim();
    this.loading.set(true);

    this.auth
      .loginTwoFactor(this.useRecoveryCode() ? { recoveryCode: value } : { code: value })
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.redirectAfterLogin(this.route.snapshot.queryParamMap.get('returnUrl'));
        },
        error: (error: unknown) => {
          if (error instanceof HttpErrorResponse && error.error?.code === 'invalid_challenge') {
            this.auth.clearChallenge();
            void this.router.navigate(['/login'], {
              queryParams: { challengeExpired: 1 },
              replaceUrl: true,
            });
            return;
          }

          control.setValue('');

          if (!this.block.handle(error)) {
            this.notifications.fromError(error);
          }
        },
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
