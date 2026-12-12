import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { ConnectivityService } from '../../core/services/connectivity.service';
import { PwaUpdateService } from '../../core/services/pwa-update.service';

type BannerMode = 'reload' | 'update' | 'offline' | null;

@Component({
  selector: 'app-pwa-banner',
  imports: [TranslatePipe],
  templateUrl: './pwa-banner.component.html',
  styleUrl: './pwa-banner.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PwaBannerComponent {
  private readonly connectivity = inject(ConnectivityService);
  private readonly updates = inject(PwaUpdateService);

  protected readonly mode = computed<BannerMode>(() => {
    if (this.updates.reloadRequired()) {
      return 'reload';
    }

    if (this.updates.updateAvailable()) {
      return 'update';
    }

    return this.connectivity.online() ? null : 'offline';
  });

  protected update(): void {
    void this.updates.applyUpdate();
  }

  protected later(): void {
    this.updates.dismiss();
  }

  protected reload(): void {
    this.updates.reload();
  }
}
