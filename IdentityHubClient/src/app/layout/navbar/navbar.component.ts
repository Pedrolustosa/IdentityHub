import { ChangeDetectionStrategy, Component, inject, output } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { AuthService } from '../../core/services/auth.service';
import { InstallPromptService } from '../../core/services/install-prompt.service';
import { NotificationService } from '../../core/services/notification.service';
import { AvatarComponent } from '../../shared/avatar/avatar.component';
import { LanguageSwitcherComponent } from '../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../shared/theme-toggle/theme-toggle.component';

@Component({
  selector: 'app-navbar',
  imports: [TranslatePipe, LanguageSwitcherComponent, ThemeToggleComponent, AvatarComponent],
  templateUrl: './navbar.component.html',
  styleUrl: './navbar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NavbarComponent {
  private readonly auth = inject(AuthService);
  private readonly installPrompt = inject(InstallPromptService);
  private readonly notifications = inject(NotificationService);

  readonly menuToggle = output<void>();

  protected readonly user = this.auth.currentUser;
  protected readonly canInstall = this.installPrompt.canInstall;

  protected install(): void {
    void this.installPrompt.install();
  }

  protected logout(): void {
    this.auth.logout();
    this.notifications.success('toast.loggedOut');
  }
}
