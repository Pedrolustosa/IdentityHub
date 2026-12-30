import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  signal,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { toDataURL } from 'qrcode';
import { finalize } from 'rxjs';
import { TwoFactorSetup, TwoFactorStatus } from '../../../core/models/two-factor.models';
import { AuthService } from '../../../core/services/auth.service';
import { TwoFactorService } from '../../../core/services/two-factor.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

type Mode = 'idle' | 'setup' | 'codes' | 'regenerate' | 'disable';
type PendingAction = 'regenerate' | 'disable';

const CODE_PATTERN = /^\d{6}$/;

@Component({
  selector: 'app-two-factor-settings',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe, ConfirmDialogComponent],
  templateUrl: './two-factor-settings.component.html',
  styleUrl: './two-factor-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TwoFactorSettingsComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly service = inject(TwoFactorService);
  private readonly auth = inject(AuthService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);

  protected readonly status = signal<TwoFactorStatus | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly mode = signal<Mode>('idle');
  protected readonly setup = signal<TwoFactorSetup | null>(null);
  protected readonly qrCode = signal<string | null>(null);
  protected readonly recoveryCodes = signal<string[]>([]);
  protected readonly pendingAction = signal<PendingAction | null>(null);

  protected readonly enableForm = this.fb.group({
    code: ['', [Validators.required, Validators.pattern(CODE_PATTERN)]],
  });

  protected readonly regenerateForm = this.fb.group({
    code: ['', [Validators.required, Validators.pattern(CODE_PATTERN)]],
  });

  protected readonly disableForm = this.fb.group({
    password: ['', Validators.required],
    code: ['', [Validators.required, Validators.maxLength(32)]],
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.clearSecrets());
  }

  ngOnInit(): void {
    this.loadStatus();
  }

  protected startSetup(): void {
    this.resetMessages();
    this.busy.set(true);

    this.service
      .setup()
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: async (setup) => {
          this.setup.set(setup);
          this.enableForm.reset();
          this.mode.set('setup');

          try {
            this.qrCode.set(await toDataURL(setup.otpAuthUri, { margin: 1, width: 192 }));
          } catch {
            this.qrCode.set(null);
          }
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected confirmEnable(): void {
    if (this.enableForm.invalid) {
      this.enableForm.markAllAsTouched();
      return;
    }

    this.resetMessages();
    this.busy.set(true);

    this.service
      .enable(this.enableForm.controls.code.value)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: (response) => {
          this.setup.set(null);
          this.qrCode.set(null);
          this.enableForm.reset();
          this.recoveryCodes.set(response.recoveryCodes);
          this.mode.set('codes');
          this.updateUser(true);
          this.loadStatus();
          this.notifications.success('toast.twoFactorEnabled');
        },
        error: (error) => {
          this.enableForm.reset();
          this.notifications.fromError(error);
        },
      });
  }

  protected acknowledgeCodes(): void {
    this.recoveryCodes.set([]);
    this.mode.set('idle');
  }

  protected open(mode: 'regenerate' | 'disable'): void {
    this.resetMessages();
    this.regenerateForm.reset();
    this.disableForm.reset();
    this.mode.set(mode);
  }

  protected cancel(): void {
    this.clearSecrets();
    this.resetMessages();
    this.mode.set('idle');
  }

  protected requestConfirmation(action: PendingAction): void {
    const form = action === 'regenerate' ? this.regenerateForm : this.disableForm;

    if (form.invalid) {
      form.markAllAsTouched();
      return;
    }

    this.pendingAction.set(action);
  }

  protected closeConfirmation(): void {
    if (!this.busy()) {
      this.pendingAction.set(null);
    }
  }

  protected confirmAction(): void {
    const action = this.pendingAction();

    if (action === 'regenerate') {
      this.regenerate();
    } else if (action === 'disable') {
      this.disable();
    }
  }

  protected copy(text: string): void {
    void navigator.clipboard
      .writeText(text)
      .then(() => this.notifications.success('toast.copied'))
      .catch(() => this.notifications.error('toast.copyFailed'));
  }

  protected codesAsText(): string {
    return this.recoveryCodes().join('\n');
  }

  protected download(): void {
    const header = this.translate.instant('profile.twoFactor.codes.fileHeader');
    const blob = new Blob([`${header}\n\n${this.codesAsText()}\n`], { type: 'text/plain' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'identityhub-recovery-codes.txt';
    link.click();
    URL.revokeObjectURL(url);
  }

  private regenerate(): void {
    this.busy.set(true);

    this.service
      .regenerateRecoveryCodes(this.regenerateForm.controls.code.value)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: (response) => {
          this.pendingAction.set(null);
          this.regenerateForm.reset();
          this.recoveryCodes.set(response.recoveryCodes);
          this.mode.set('codes');
          this.loadStatus();
          this.notifications.success('toast.recoveryCodesRegenerated');
        },
        error: (error) => {
          this.pendingAction.set(null);
          this.regenerateForm.reset();
          this.notifications.fromError(error);
        },
      });
  }

  private disable(): void {
    const { password, code } = this.disableForm.getRawValue();
    this.busy.set(true);

    this.service
      .disable(password, code.trim())
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: () => {
          this.pendingAction.set(null);
          this.disableForm.reset();
          this.mode.set('idle');
          this.notifications.success('toast.twoFactorDisabled');
          this.updateUser(false);
          this.loadStatus();
        },
        error: (error) => {
          this.pendingAction.set(null);
          this.disableForm.reset();
          this.notifications.fromError(error);
        },
      });
  }

  private loadStatus(): void {
    this.loading.set(true);

    this.service
      .status()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (status) => this.status.set(status),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  private updateUser(twoFactorEnabled: boolean): void {
    const user = this.auth.currentUser();

    if (user) {
      this.auth.setUser({ ...user, twoFactorEnabled });
    }
  }

  private clearSecrets(): void {
    this.setup.set(null);
    this.qrCode.set(null);
    this.recoveryCodes.set([]);
    this.enableForm.reset();
    this.regenerateForm.reset();
    this.disableForm.reset();
  }

  private resetMessages(): void {
    this.error.set(null);
  }
}
