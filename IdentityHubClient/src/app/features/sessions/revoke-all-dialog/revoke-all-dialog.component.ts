import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-revoke-all-dialog',
  imports: [DialogFocusDirective, TranslatePipe],
  templateUrl: './revoke-all-dialog.component.html',
  styleUrl: './revoke-all-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'cancel()' },
})
export class RevokeAllDialogComponent {
  private readonly translate = inject(TranslateService);

  readonly busy = input(false);

  readonly confirmed = output<boolean>();
  readonly cancelled = output<void>();

  protected readonly isConfirming = signal(false);
  protected readonly keepCurrent = signal(true);
  protected readonly typed = signal('');

  protected matches(): boolean {
    return this.typed().trim() === this.translate.instant('security.revokeAll.word');
  }

  protected toggleKeepCurrent(event: Event): void {
    this.keepCurrent.set((event.target as HTMLInputElement).checked);
  }

  protected updateTyped(event: Event): void {
    this.typed.set((event.target as HTMLInputElement).value);
  }

  protected submit(event: Event): void {
    event.preventDefault();

    if (this.busy()) {
      return;
    }

    if (!this.isConfirming()) {
      this.isConfirming.set(true);
    } else if (this.matches()) {
      this.confirmed.emit(this.keepCurrent());
    }
  }

  protected cancel(): void {
    if (!this.busy()) {
      this.cancelled.emit();
    }
  }
}
