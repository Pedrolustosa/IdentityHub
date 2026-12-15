import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { catchError, finalize, of } from 'rxjs';
import { RoleName, Roles, isSystemRole } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';
import { NotificationService } from '../../../core/services/notification.service';
import { matchFields, strongPassword } from '../../../core/validators/form.validators';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, LanguageSwitcherComponent, ThemeToggleComponent],
  templateUrl: './register.component.html',
  styleUrl: './register.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RegisterComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);

  protected readonly roles = signal<RoleName[]>([Roles.User]);
  protected readonly isSystemRole = isSystemRole;

  protected readonly form = this.fb.group(
    {
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      email: ['', [Validators.required, Validators.email]],
      phoneNumber: [''],
      password: ['', [Validators.required, Validators.minLength(8), strongPassword]],
      confirmPassword: ['', Validators.required],
      role: [{ value: Roles.User as RoleName, disabled: true }, Validators.required],
    },
    { validators: [matchFields('password', 'confirmPassword')] },
  );

  protected readonly loading = signal(false);

  constructor() {
    this.auth
      .registrationRoles()
      .pipe(
        catchError(() => of<RoleName[]>([])),
        takeUntilDestroyed(),
      )
      .subscribe((roles) => this.applyRoles(roles));
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { fullName, email, phoneNumber, password, role } = this.form.getRawValue();

    this.loading.set(true);

    this.auth
      .register({ fullName, email, phoneNumber: phoneNumber.trim() || null, password, role })
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => void this.router.navigate(['/login'], { queryParams: { registered: 1 } }),
        error: (error) => this.notifications.fromError(error),
      });
  }

  private applyRoles(roles: RoleName[]): void {
    if (roles.length === 0) {
      return;
    }

    const { role } = this.form.controls;

    this.roles.set(roles);

    if (!roles.includes(role.value)) {
      role.setValue(roles[0]);
    }

    if (roles.length > 1) {
      role.enable();
    }
  }
}
