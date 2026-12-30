import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { NotificationService } from '../../../core/services/notification.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-client-secret-dialog',
  imports: [DialogFocusDirective, TranslatePipe],
  templateUrl: './client-secret-dialog.component.html',
  styleUrl: './client-secret-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientSecretDialogComponent {
  readonly clientId = input.required<string>();
  readonly secret = input.required<string>();

  readonly closed = output<void>();

  private readonly notifications = inject(NotificationService);

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.secret());
      this.notifications.success('toast.copied');
    } catch {
      this.notifications.error('toast.copyFailed');
    }
  }
}
