import { ChangeDetectionStrategy, Component, computed, inject, output } from '@angular/core';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { AuthService } from '../../core/services/auth.service';
import { InstallPromptService } from '../../core/services/install-prompt.service';
import { LanguageService } from '../../core/services/language.service';
import { NotificationService } from '../../core/services/notification.service';
import { PermissionService } from '../../core/services/permission.service';
import { formatRemaining, remainingSeconds } from '../../core/utils/duration';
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
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly language = inject(LanguageService);

  readonly menuToggle = output<void>();

  protected readonly user = this.auth.currentUser;
  protected readonly canInstall = this.installPrompt.canInstall;

  protected readonly temporaryAccess = computed(() => {
    this.language.current();
    const now = this.permissions.now();

    return this.permissions
      .temporaryGrants()
      .map((grant) => ({ role: grant.roleName, seconds: remainingSeconds(grant.expiresAt, now) }))
      .filter((grant) => grant.seconds > 0)
      .map((grant) => ({
        role: grant.role,
        remaining: formatRemaining(grant.seconds, this.translate),
      }));
  });

  protected install(): void {
    void this.installPrompt.install();
  }

  protected logout(): void {
    this.auth.logout();
    this.notifications.success('toast.loggedOut');
  }
}
