import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Subscription, finalize } from 'rxjs';
import {
  CheckAccessRequest,
  CheckAccessResponse,
  EffectiveAccess,
  EffectivePermission,
  PickedUser,
} from '../../../core/models/access.models';
import { Permission, PermissionGroup } from '../../../core/models/role.models';
import { AccessService } from '../../../core/services/access.service';
import { LanguageService } from '../../../core/services/language.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { AccessUserPickerComponent } from '../access-user-picker/access-user-picker.component';

interface EffectiveGroup {
  resource: string;
  permissions: EffectivePermission[];
}

@Component({
  selector: 'app-user-access-tab',
  imports: [TranslatePipe, RouterLink, AccessUserPickerComponent],
  templateUrl: './user-access-tab.component.html',
  styleUrl: './user-access-tab.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserAccessTabComponent {
  private readonly access = inject(AccessService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private explainRequest?: Subscription;

  readonly groups = input.required<PermissionGroup[]>();
  readonly canSearchUsers = input(true);

  protected readonly user = signal<PickedUser | null>(null);
  protected readonly effective = signal<EffectiveAccess | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly permission = signal<Permission>('');
  protected readonly checked = signal<CheckAccessRequest | null>(null);
  protected readonly check = signal<CheckAccessResponse | null>(null);
  protected readonly checking = signal(false);
  protected readonly checkError = signal<string | null>(null);
  protected readonly explanation = signal<string | null>(null);
  protected readonly explaining = signal(false);
  protected readonly explainError = signal<string | null>(null);
  protected readonly aiAvailable = this.access.aiAvailable;

  protected readonly grouped = computed<EffectiveGroup[]>(() => {
    const effective = this.effective();

    if (!effective) {
      return [];
    }

    return this.groups()
      .map((group) => ({
        resource: group.resource,
        permissions: effective.permissions.filter((item) =>
          group.permissions.includes(item.permission),
        ),
      }))
      .filter((group) => group.permissions.length > 0);
  });

  protected pick(user: PickedUser | null): void {
    this.user.set(user);
    this.effective.set(null);
    this.error.set(null);
    this.resetCheck();

    if (!user) {
      return;
    }

    this.loading.set(true);

    this.access
      .effective(user.id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (effective) => {
          if (this.user()?.id === effective.userId) {
            this.effective.set(effective);
          }
        },
        error: (error: unknown) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected onPermissionChange(event: Event): void {
    this.permission.set((event.target as HTMLSelectElement).value);
    this.resetCheck();
  }

  protected runCheck(): void {
    const user = this.user();
    const permission = this.permission();

    if (!user || !permission || this.checking()) {
      return;
    }

    const request: CheckAccessRequest = { userId: user.id, permission };
    this.resetCheck();
    this.checking.set(true);

    this.access
      .check(request)
      .pipe(
        finalize(() => this.checking.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          this.checked.set(request);
          this.check.set(response);
        },
        error: (error: unknown) => this.checkError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected explain(): void {
    const request = this.checked();

    if (!request || this.explaining()) {
      return;
    }

    this.explanation.set(null);
    this.explainError.set(null);
    this.explaining.set(true);

    this.explainRequest = this.access
      .explain({ language: this.language.current(), check: request })
      .pipe(
        finalize(() => this.explaining.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => this.explanation.set(response.explanation),
        error: (error: unknown) => this.explainError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected expiry(value: string | null | undefined): string {
    if (!value) {
      return '';
    }

    return new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
      dateStyle: 'short',
      timeStyle: 'short',
    }).format(new Date(value));
  }

  private resetCheck(): void {
    this.explainRequest?.unsubscribe();
    this.checked.set(null);
    this.check.set(null);
    this.checkError.set(null);
    this.explanation.set(null);
    this.explainError.set(null);
    this.explaining.set(false);
  }
}
