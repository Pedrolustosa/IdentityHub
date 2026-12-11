import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Observable, finalize, forkJoin } from 'rxjs';
import { UserListItem } from '../../../core/models/user-admin.models';
import { getErrorMessage } from '../../../core/utils/api-error';
import { UsersAdminService } from '../users-admin.service';

@Component({
  selector: 'app-user-roles-dialog',
  imports: [TranslatePipe],
  templateUrl: './user-roles-dialog.component.html',
  styleUrl: './user-roles-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'close()' },
})
export class UserRolesDialogComponent implements OnInit {
  private readonly service = inject(UsersAdminService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  readonly user = input.required<UserListItem>();
  readonly saved = output<void>();
  readonly closed = output<void>();

  protected readonly roles = signal<string[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.selected.set(new Set(this.user().roles));

    this.service
      .getRoles()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (roles) => this.roles.set(roles),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected toggle(role: string, checked: boolean): void {
    this.selected.update((current) => {
      const next = new Set(current);

      if (checked) {
        next.add(role);
      } else {
        next.delete(role);
      }

      return next;
    });
  }

  protected save(): void {
    const user = this.user();
    const selected = this.selected();
    const requests: Observable<void>[] = [
      ...[...selected].filter((role) => !user.roles.includes(role)).map((role) => this.service.assignRole(user.id, role)),
      ...user.roles.filter((role) => !selected.has(role)).map((role) => this.service.removeRole(user.id, role)),
    ];

    if (requests.length === 0) {
      this.closed.emit();
      return;
    }

    this.saving.set(true);
    this.error.set(null);

    forkJoin(requests)
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => this.saved.emit(),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected close(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
