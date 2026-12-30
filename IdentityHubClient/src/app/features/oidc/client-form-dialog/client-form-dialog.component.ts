import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { Observable, finalize, map } from 'rxjs';
import {
  OidcClient,
  OidcClientSecretResponse,
  OidcClientType,
  OidcConsentType,
  OidcMaxUris,
  OidcScopeNames,
  isValidRedirectUri,
} from '../../../core/models/oidc.models';
import { OidcClientService } from '../../../core/services/oidc-client.service';
import { NotificationService } from '../../../core/services/notification.service';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

type UriList = 'redirect' | 'postLogout';

@Component({
  selector: 'app-client-form-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe, ConfirmDialogComponent],
  templateUrl: './client-form-dialog.component.html',
  styleUrl: './client-form-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'onEscape()' },
})
export class ClientFormDialogComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly service = inject(OidcClientService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly client = input<OidcClient | null>(null);

  readonly saved = output<OidcClientSecretResponse>();
  readonly cancelled = output<void>();

  protected readonly scopeNames = OidcScopeNames;
  protected readonly maxUris = OidcMaxUris;

  protected readonly form = this.fb.group({
    displayName: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(80)]],
    clientId: [
      '',
      [
        Validators.required,
        Validators.minLength(3),
        Validators.maxLength(64),
        Validators.pattern(/^[a-z0-9_-]+$/),
      ],
    ],
  });

  protected readonly type = signal<OidcClientType>('Public');
  protected readonly consentType = signal<OidcConsentType>('Explicit');
  protected readonly redirectUris = signal<string[]>(['']);
  protected readonly postLogoutUris = signal<string[]>([]);
  protected readonly scopes = signal<ReadonlySet<string>>(new Set(['openid', 'profile', 'email']));
  protected readonly confirmingImplicit = signal(false);
  protected readonly submitted = signal(false);
  protected readonly saving = signal(false);

  protected readonly editing = computed(() => this.client() !== null);

  protected readonly redirectInvalid = computed(() => this.listInvalid(this.redirectUris(), 1));
  protected readonly postLogoutInvalid = computed(() => this.listInvalid(this.postLogoutUris(), 0));

  private clientIdEdited = false;

  ngOnInit(): void {
    const client = this.client();

    if (client) {
      this.form.setValue({ displayName: client.displayName, clientId: client.clientId });
      this.form.controls.clientId.disable();
      this.type.set(client.type);
      this.consentType.set(client.consentType);
      this.redirectUris.set([...client.redirectUris]);
      this.postLogoutUris.set([...client.postLogoutRedirectUris]);
      this.scopes.set(new Set(client.allowedScopes));
      return;
    }

    this.form.controls.displayName.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((name) => {
        if (!this.clientIdEdited) {
          this.form.controls.clientId.setValue(this.suggestClientId(name));
        }
      });
  }

  protected onClientIdInput(): void {
    this.clientIdEdited = true;
  }

  protected setType(type: OidcClientType): void {
    if (!this.editing()) {
      this.type.set(type);
    }
  }

  protected setConsent(consent: OidcConsentType): void {
    if (consent === 'Implicit' && this.consentType() !== 'Implicit') {
      this.confirmingImplicit.set(true);
      return;
    }

    this.consentType.set(consent);
  }

  protected confirmImplicit(): void {
    this.consentType.set('Implicit');
    this.confirmingImplicit.set(false);
  }

  protected cancelImplicit(): void {
    this.consentType.set('Explicit');
    this.confirmingImplicit.set(false);
  }

  protected toggleScope(scope: string): void {
    if (scope === 'openid') {
      return;
    }

    this.scopes.update((current) => {
      const next = new Set(current);

      if (next.has(scope)) {
        next.delete(scope);
      } else {
        next.add(scope);
      }

      return next;
    });
  }

  protected uris(list: UriList): string[] {
    return list === 'redirect' ? this.redirectUris() : this.postLogoutUris();
  }

  protected updateUri(list: UriList, index: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.listSignal(list).update((items) =>
      items.map((item, position) => (position === index ? value : item)),
    );
  }

  protected addUri(list: UriList): void {
    this.listSignal(list).update((items) => (items.length < OidcMaxUris ? [...items, ''] : items));
  }

  protected removeUri(list: UriList, index: number): void {
    this.listSignal(list).update((items) => items.filter((_, position) => position !== index));
  }

  protected isUriInvalid(value: string): boolean {
    return this.submitted() && !isValidRedirectUri(value);
  }

  protected hasError(control: 'displayName' | 'clientId', error: string): boolean {
    const field = this.form.controls[control];
    return (field.touched || this.submitted()) && field.hasError(error);
  }

  protected onEscape(): void {
    if (!this.confirmingImplicit()) {
      this.cancel();
    }
  }

  protected cancel(): void {
    if (!this.saving()) {
      this.cancelled.emit();
    }
  }

  protected submit(): void {
    this.submitted.set(true);
    this.form.markAllAsTouched();

    if (this.form.invalid || this.redirectInvalid() || this.postLogoutInvalid() || this.saving()) {
      return;
    }

    this.saving.set(true);

    const values = this.form.getRawValue();
    const common = {
      displayName: values.displayName.trim(),
      consentType: this.consentType(),
      redirectUris: this.redirectUris(),
      postLogoutRedirectUris: this.postLogoutUris(),
      allowedScopes: OidcScopeNames.filter((scope) => this.scopes().has(scope)),
    };

    const client = this.client();
    const request$: Observable<OidcClientSecretResponse> = client
      ? this.service
          .update(client.id, common)
          .pipe(map((updated) => ({ client: updated, secret: null })))
      : this.service.create({ ...common, clientId: values.clientId, type: this.type() });

    request$
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => this.saved.emit(response),
        error: (error) => this.notifications.fromError(error),
      });
  }

  private listSignal(list: UriList) {
    return list === 'redirect' ? this.redirectUris : this.postLogoutUris;
  }

  private listInvalid(items: string[], min: number): boolean {
    return (
      items.length < min ||
      items.length > OidcMaxUris ||
      items.some((item) => !isValidRedirectUri(item)) ||
      new Set(items).size !== items.length
    );
  }

  private suggestClientId(name: string): string {
    return name
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '')
      .slice(0, 64);
  }
}
