import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { switchMap } from 'rxjs';
import { AuthorizeInfo } from '../../../core/models/oidc.models';
import { AuthService } from '../../../core/services/auth.service';
import { OidcAuthorizeService } from '../../../core/services/oidc-authorize.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { ThemeToggleComponent } from '../../../shared/theme-toggle/theme-toggle.component';
import { ConsentCardComponent } from '../consent-card/consent-card.component';

type AuthorizeState = 'loading' | 'redirecting' | 'consent' | 'error';

@Component({
  selector: 'app-oidc-authorize',
  imports: [
    TranslatePipe,
    RouterLink,
    LanguageSwitcherComponent,
    ThemeToggleComponent,
    ConsentCardComponent,
  ],
  templateUrl: './authorize.component.html',
  styleUrl: './authorize.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OidcAuthorizeComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly oidc = inject(OidcAuthorizeService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  private readonly query = this.buildQuery(false);

  protected readonly user = this.auth.currentUser;
  protected readonly state = signal<AuthorizeState>('loading');
  protected readonly info = signal<AuthorizeInfo | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    if (!this.auth.isAuthenticated()) {
      void this.router.navigate(['/login'], {
        queryParams: { returnUrl: `/oidc/authorize${this.query}` },
        replaceUrl: true,
      });
      return;
    }

    this.oidc
      .createSession()
      .pipe(
        switchMap(() => this.oidc.authorizeInfo(this.query)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (info) => {
          this.info.set(info);

          if (info.consentRequired) {
            this.state.set('consent');
            return;
          }

          this.state.set('redirecting');
          window.location.assign(this.oidc.connectUrl(this.query));
        },
        error: (error) => this.fail(error),
      });
  }

  protected allow(): void {
    const info = this.info();

    if (!info || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.oidc
      .grant(
        info.clientId,
        info.scopes.map((scope) => scope.name),
      )
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.state.set('redirecting');
          window.location.assign(this.oidc.connectUrl(this.buildQuery(true)));
        },
        error: (error) => {
          this.busy.set(false);
          this.fail(error);
        },
      });
  }

  protected deny(): void {
    if (this.busy()) {
      return;
    }

    this.busy.set(true);

    this.oidc
      .deny(this.query)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.state.set('redirecting');
          window.location.assign(response.redirectUrl);
        },
        error: (error) => {
          this.busy.set(false);
          this.fail(error);
        },
      });
  }

  protected notMe(): void {
    this.busy.set(true);
    this.auth.logout(`/oidc/authorize${this.query}`);
  }

  private fail(error: unknown): void {
    this.error.set(getErrorMessage(error, this.translate));
    this.state.set('error');
  }

  private buildQuery(withoutPrompt: boolean): string {
    const map = this.route.snapshot.queryParamMap;
    const params = new URLSearchParams();

    for (const key of map.keys) {
      if (withoutPrompt && key === 'prompt') {
        continue;
      }

      for (const value of map.getAll(key)) {
        params.append(key, value);
      }
    }

    const query = params.toString();
    return query ? `?${query}` : '';
  }
}
