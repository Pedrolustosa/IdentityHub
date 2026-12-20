import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import {
  Subject,
  catchError,
  debounceTime,
  distinctUntilChanged,
  map,
  of,
  switchMap,
  tap,
} from 'rxjs';
import { PickedUser } from '../../../core/models/access.models';
import { UserListItem } from '../../../core/models/user-admin.models';
import { getErrorMessage } from '../../../core/utils/api-error';
import { UsersAdminService } from '../../users/users-admin.service';

@Component({
  selector: 'app-access-user-picker',
  imports: [TranslatePipe],
  templateUrl: './access-user-picker.component.html',
  styleUrl: './access-user-picker.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessUserPickerComponent {
  private readonly users = inject(UsersAdminService);
  private readonly translate = inject(TranslateService);
  private readonly search$ = new Subject<string>();

  readonly selected = input<PickedUser | null>(null);
  readonly enabled = input(true);
  readonly label = input('access.picker.label');

  readonly picked = output<PickedUser | null>();

  protected readonly term = signal('');
  protected readonly results = signal<UserListItem[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.search$
      .pipe(
        debounceTime(400),
        distinctUntilChanged(),
        tap(() => this.error.set(null)),
        switchMap((term) => {
          if (term.trim().length < 2) {
            this.loading.set(false);
            return of<UserListItem[]>([]);
          }

          this.loading.set(true);

          return this.users
            .list({ search: term, role: null, isActive: null, page: 1, pageSize: 8 })
            .pipe(
              map((page) => page.items),
              catchError((error: unknown) => {
                this.error.set(getErrorMessage(error, this.translate));
                return of<UserListItem[]>([]);
              }),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((items) => {
        this.loading.set(false);
        this.results.set(items);
      });
  }

  protected onInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.term.set(value);
    this.search$.next(value);
  }

  protected choose(user: UserListItem): void {
    this.results.set([]);
    this.term.set('');
    this.search$.next('');
    this.picked.emit({ id: user.id, fullName: user.fullName, email: user.email });
  }

  protected clear(): void {
    this.picked.emit(null);
  }
}
