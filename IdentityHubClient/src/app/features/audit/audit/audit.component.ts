import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Subject, catchError, debounceTime, finalize, of, switchMap } from 'rxjs';
import { AuditAction, AuditFilters, AuditLog } from '../../../core/models/audit.models';
import { PagedResponse } from '../../../core/models/user-admin.models';
import { AuditService } from '../../../core/services/audit.service';
import { LanguageService } from '../../../core/services/language.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { AuditStatusComponent } from '../audit-status/audit-status.component';

type ResultFilter = 'all' | 'success' | 'failure';

const SHORT_HASH_LENGTH = 12;

const TRANSLATED_REASONS = new Set([
  'invalid_credentials',
  'account_deactivated',
  'locked_out',
  'email_not_confirmed',
]);

@Component({
  selector: 'app-audit',
  imports: [TranslatePipe, AuditStatusComponent],
  templateUrl: './audit.component.html',
  styleUrl: './audit.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuditComponent {
  private readonly service = inject(AuditService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);

  private readonly search$ = new Subject<string>();
  private readonly reload$ = new Subject<void>();

  protected readonly pageSizeOptions = [10, 20, 50];

  protected readonly actions = signal<AuditAction[]>([]);
  protected readonly searchText = signal('');
  protected readonly search = signal('');
  protected readonly action = signal<AuditAction | null>(null);
  protected readonly resultFilter = signal<ResultFilter>('all');
  protected readonly from = signal('');
  protected readonly to = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);

  protected readonly result = signal<PagedResponse<AuditLog> | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly logs = computed(() => this.result()?.items ?? []);
  protected readonly totalCount = computed(() => this.result()?.totalCount ?? 0);
  protected readonly totalPages = computed(() => Math.max(this.result()?.totalPages ?? 0, 1));
  protected readonly hasFilters = computed(
    () =>
      this.searchText().trim() !== '' ||
      this.action() !== null ||
      this.resultFilter() !== 'all' ||
      this.from() !== '' ||
      this.to() !== '',
  );

  private readonly dateFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
        dateStyle: 'short',
        timeStyle: 'medium',
      }),
  );

  private readonly filters = computed<AuditFilters>(() => ({
    search: this.search(),
    action: this.action(),
    succeeded: this.resultFilter() === 'all' ? null : this.resultFilter() === 'success',
    from: this.from() || null,
    to: this.to() || null,
    page: this.page(),
    pageSize: this.pageSize(),
  }));

  constructor() {
    this.service
      .actions()
      .pipe(
        catchError(() => of([])),
        takeUntilDestroyed(),
      )
      .subscribe((actions) => this.actions.set(actions));

    this.search$
      .pipe(debounceTime(400), takeUntilDestroyed())
      .subscribe((search) => {
        if (search === this.search()) {
          return;
        }

        this.search.set(search);
        this.applyFilter();
      });

    this.reload$
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          this.error.set(null);

          return this.service.list(this.filters()).pipe(
            catchError((error) => {
              this.error.set(getErrorMessage(error, this.translate));
              this.result.set(null);
              return of(null);
            }),
            finalize(() => this.loading.set(false)),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (result) {
          this.result.set(result);
        }
      });

    this.reload$.next();
  }

  protected formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected shortHash(hash: string): string {
    return hash.slice(0, SHORT_HASH_LENGTH);
  }

  protected reasonKey(details: string | null): string | null {
    return details && TRANSLATED_REASONS.has(details) ? `audit.reasons.${details}` : null;
  }

  protected onSearch(value: string): void {
    this.searchText.set(value);
    this.search$.next(value.trim());
  }

  protected onActionChange(value: string): void {
    this.action.set(value || null);
    this.applyFilter();
  }

  protected onResultChange(value: string): void {
    this.resultFilter.set(value === 'success' || value === 'failure' ? value : 'all');
    this.applyFilter();
  }

  protected onFromChange(value: string): void {
    this.from.set(value);
    this.applyFilter();
  }

  protected onToChange(value: string): void {
    this.to.set(value);
    this.applyFilter();
  }

  protected onPageSizeChange(value: string): void {
    this.pageSize.set(Number(value));
    this.applyFilter();
  }

  protected clearFilters(): void {
    this.searchText.set('');
    this.search.set('');
    this.search$.next('');
    this.action.set(null);
    this.resultFilter.set('all');
    this.from.set('');
    this.to.set('');
    this.applyFilter();
  }

  protected goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) {
      return;
    }

    this.page.set(page);
    this.reload$.next();
  }

  protected retry(): void {
    this.reload$.next();
  }

  private applyFilter(): void {
    this.page.set(1);
    this.reload$.next();
  }
}
