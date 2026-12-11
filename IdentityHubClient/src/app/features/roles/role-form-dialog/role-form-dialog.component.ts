import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { Role, RoleFormRequest } from '../../../core/models/role.models';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';

export const ROLE_NAME_PATTERN = /^[\p{L}\p{N}_-]+(?: [\p{L}\p{N}_-]+)*$/u;

@Component({
  selector: 'app-role-form-dialog',
  imports: [ReactiveFormsModule, TranslatePipe],
  templateUrl: './role-form-dialog.component.html',
  styleUrl: './role-form-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'cancel()' },
})
export class RoleFormDialogComponent implements OnInit {
  readonly role = input<Role | null>(null);
  readonly saved = output<Role>();
  readonly closed = output<void>();

  private readonly roles = inject(RoleService);
  private readonly translate = inject(TranslateService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(50), Validators.pattern(ROLE_NAME_PATTERN)]],
    description: ['', [Validators.maxLength(200)]],
  });

  ngOnInit(): void {
    const role = this.role();

    if (role) {
      this.form.setValue({ name: role.name, description: role.description ?? '' });
    }
  }

  protected hasError(control: 'name' | 'description', error: string): boolean {
    const field = this.form.controls[control];
    return field.touched && field.hasError(error);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    const request: RoleFormRequest = {
      name: value.name.trim(),
      description: value.description.trim() || null,
    };
    const role = this.role();

    this.saving.set(true);
    this.error.set(null);

    (role ? this.roles.update(role.id, request) : this.roles.create(request))
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => this.saved.emit(result),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected cancel(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
