import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { NotificationService } from '../../../core/services/notification.service';
import { UserService } from '../../../core/services/user.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { strongPassword } from '../../../core/validators/form.validators';
import { AvatarEditorComponent } from '../avatar-editor/avatar-editor.component';
import { ConnectedAppsComponent } from '../connected-apps/connected-apps.component';
import { TwoFactorSettingsComponent } from '../two-factor-settings/two-factor-settings.component';

function passwordChange(group: AbstractControl): ValidationErrors | null {
  const current = group.get('currentPassword')?.value as string;
  const next = group.get('newPassword')?.value as string;
  const confirm = group.get('confirmNewPassword')?.value as string;

  if (!next) {
    return null;
  }

  const errors: ValidationErrors = {};

  if (!current) {
    errors['currentRequired'] = true;
  }

  if (next !== confirm) {
    errors['mismatch'] = true;
  }

  return Object.keys(errors).length > 0 ? errors : null;
}

@Component({
  selector: 'app-profile',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    TranslatePipe,
    TwoFactorSettingsComponent,
    AvatarEditorComponent,
    ConnectedAppsComponent,
  ],
  templateUrl: './profile.component.html',
  styleUrl: './profile.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProfileComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly userService = inject(UserService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);

  protected readonly user = this.auth.currentUser;

  protected readonly form = this.fb.group(
    {
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      phoneNumber: [''],
      currentPassword: [''],
      newPassword: ['', [Validators.minLength(8), strongPassword]],
      confirmNewPassword: [''],
    },
    { validators: [passwordChange] },
  );

  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.userService
      .getMe()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (user) => {
          this.auth.setUser(user);
          this.form.patchValue({ fullName: user.fullName, phoneNumber: user.phoneNumber ?? '' });
        },
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { fullName, phoneNumber, currentPassword, newPassword } = this.form.getRawValue();

    this.saving.set(true);

    this.userService
      .updateMe({
        fullName,
        phoneNumber: phoneNumber.trim() || null,
        currentPassword: currentPassword || null,
        newPassword: newPassword || null,
      })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (user) => {
          this.auth.setUser(user);
          this.form.patchValue({ currentPassword: '', newPassword: '', confirmNewPassword: '' });
          this.form.markAsUntouched();
          this.notifications.success('toast.profileUpdated');
        },
        error: (error) => this.notifications.fromError(error),
      });
  }
}
