import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { Roles } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, LanguageSwitcherComponent],
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly translate = inject(TranslateService);

  protected readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(this.initialError());
  protected readonly info = signal<string | null>(this.initialInfo());

  private initialError(): string | null {
    return this.route.snapshot.queryParamMap.has('challengeExpired')
      ? this.translate.instant('errors.codes.invalid_challenge')
      : null;
  }

  private initialInfo(): string | null {
    const query = this.route.snapshot.queryParamMap;

    if (query.has('passwordReset')) {
      return 'auth.login.passwordReset';
    }

    return query.has('registered') ? 'auth.login.registered' : null;
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.info.set(null);

    this.auth
      .login(this.form.getRawValue())
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (response) => {
          const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');

          if (response.requiresTwoFactor) {
            void this.router.navigate(['/login/two-factor'], {
              queryParams: returnUrl?.startsWith('/') ? { returnUrl } : {},
            });
            return;
          }

          void this.router.navigateByUrl(
            returnUrl?.startsWith('/') ? returnUrl : this.auth.hasRole(Roles.Admin) ? '/dashboard' : '/profile',
          );
        },
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }
}
