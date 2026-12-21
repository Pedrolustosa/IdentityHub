import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { AuthService } from './core/services/auth.service';
import { InstallPromptService } from './core/services/install-prompt.service';
import { LanguageService } from './core/services/language.service';
import { PermissionService } from './core/services/permission.service';
import { PwaBannerComponent } from './shared/pwa-banner/pwa-banner.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, PwaBannerComponent, TranslatePipe],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppComponent {
  private readonly auth = inject(AuthService);

  protected readonly sessionUnavailable = computed(
    () => this.auth.sessionState() === 'unavailable',
  );

  constructor() {
    inject(LanguageService);
    inject(PermissionService);
    inject(InstallPromptService);
  }

  protected retry(): void {
    this.auth.restoreSession();
  }
}
