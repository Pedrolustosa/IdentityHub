import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { NotificationService } from '../../../core/services/notification.service';
import { UserService } from '../../../core/services/user.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { AvatarEditorComponent } from '../avatar-editor/avatar-editor.component';
import { ConnectedAppsComponent } from '../connected-apps/connected-apps.component';
import { TwoFactorSettingsComponent } from '../two-factor-settings/two-factor-settings.component';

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

  protected readonly form = this.fb.group({
    fullName: ['', [Validators.required, Validators.maxLength(150)]],
    phoneNumber: [''],
  });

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

    const { fullName, phoneNumber } = this.form.getRawValue();

    this.saving.set(true);

    this.userService
      .updateMe({
        fullName,
        phoneNumber: phoneNumber.trim() || null,
      })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (user) => {
          this.auth.setUser(user);
          this.form.markAsUntouched();
          this.notifications.success('toast.profileUpdated');
        },
        error: (error) => this.notifications.fromError(error),
      });
  }
}
