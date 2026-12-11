import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';

@Component({
  selector: 'app-client-secret-dialog',
  imports: [TranslatePipe],
  templateUrl: './client-secret-dialog.component.html',
  styleUrl: './client-secret-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientSecretDialogComponent {
  readonly clientId = input.required<string>();
  readonly secret = input.required<string>();

  readonly closed = output<void>();

  protected readonly copied = signal(false);

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.secret());
      this.copied.set(true);
    } catch {
      this.copied.set(false);
    }
  }
}
