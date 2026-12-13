import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';

@Component({
  selector: 'app-oidc-signed-out',
  imports: [TranslatePipe, RouterLink, LanguageSwitcherComponent, ThemeToggleComponent],
  templateUrl: './signed-out.component.html',
  styleUrl: './signed-out.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OidcSignedOutComponent {}
