import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { AuthService } from '../../../core/services/auth.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';

type ConfirmationState = 'confirming' | 'confirmed' | 'failed' | 'invalidLink';

interface ConfirmationLink {
  userId: string;
  token: string;
}

@Component({
  selector: 'app-confirm-email',
  imports: [RouterLink, TranslatePipe, LanguageSwitcherComponent, ThemeToggleComponent],
  templateUrl: './confirm-email.component.html',
  styleUrl: './confirm-email.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmEmailComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly translate = inject(TranslateService);

  protected readonly state = signal<ConfirmationState>('confirming');
  protected readonly error = signal<string | null>(null);

  constructor() {
    const fragment = this.route.snapshot.fragment;

    if (fragment) {
      void this.router.navigate([], { relativeTo: this.route, replaceUrl: true });
    }

    const link = readLink(fragment);

    if (!link) {
      this.state.set('invalidLink');
      return;
    }

    this.auth.confirmEmail(link.userId, link.token).subscribe({
      next: () => this.state.set('confirmed'),
      error: (error) => {
        this.error.set(getErrorMessage(error, this.translate));
        this.state.set('failed');
      },
    });
  }
}

function readLink(fragment: string | null): ConfirmationLink | null {
  if (!fragment) {
    return null;
  }

  const params = new URLSearchParams(fragment.replaceAll('+', '%2B'));
  const userId = params.get('userId')?.trim();
  const token = params.get('token')?.trim();

  return userId && token ? { userId, token } : null;
}
