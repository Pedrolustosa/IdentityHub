import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { InstallPromptService } from './core/services/install-prompt.service';
import { LanguageService } from './core/services/language.service';
import { PermissionService } from './core/services/permission.service';
import { PwaBannerComponent } from './shared/pwa-banner/pwa-banner.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, PwaBannerComponent],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppComponent {
  constructor() {
    inject(LanguageService);
    inject(PermissionService);
    inject(InstallPromptService);
  }
}
