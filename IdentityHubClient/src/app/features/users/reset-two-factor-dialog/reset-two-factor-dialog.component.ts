import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { UserListItem } from '../../../core/models/user-admin.models';
import { LanguageService } from '../../../core/services/language.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { LoginBlock } from '../../../core/utils/login-block';
import { UsersAdminService } from '../users-admin.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-reset-two-factor-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './reset-two-factor-dialog.component.html',
  styleUrl: './reset-two-factor-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'close()' },
})
export class ResetTwoFactorDialogComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly service = inject(UsersAdminService);
  private readonly translate = inject(TranslateService);
  private readonly language = inject(LanguageService);
  private readonly destroyRef = inject(DestroyRef);

  readonly user = input.required<UserListItem>();
  readonly completed = output<void>();
  readonly closed = output<void>();

  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = this.fb.group({
    password: ['', Validators.required],
  });
  protected readonly block = new LoginBlock(this.form, this.destroyRef);

  protected submit(): void {
    if (this.form.invalid || this.block.minutes() !== null) {
      this.form.markAllAsTouched();
      return;
    }

    const { password } = this.form.getRawValue();
    this.saving.set(true);
    this.error.set(null);

    this.service
      .resetTwoFactor(this.user().id, password, this.language.current())
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.form.reset();
          this.completed.emit();
        },
        error: (error) => {
          this.form.controls.password.reset();
          this.block.handle(error);
          this.error.set(getErrorMessage(error, this.translate));
        },
      });
  }

  protected close(): void {
    if (this.saving()) {
      return;
    }

    this.form.reset();
    this.closed.emit();
  }
}
