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
  AccessRisk,
  MaxScenarioChanges,
  PickedUser,
  RiskSeverity,
  ScenarioChange,
  ScenarioChangeType,
  ScenarioChangeTypes,
  SimulateRequest,
  SimulationResponse,
} from '../../../core/models/access.models';
import { Permission, PermissionGroup, Role } from '../../../core/models/role.models';
import { AccessService } from '../../../core/services/access.service';
import { LanguageService } from '../../../core/services/language.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { AccessUserPickerComponent } from '../access-user-picker/access-user-picker.component';

interface ScenarioRow {
  id: number;
  type: ScenarioChangeType;
  user: PickedUser | null;
  roleName: string;
  permission: Permission;
}

const SeverityOrder: Record<RiskSeverity, number> = { critical: 0, warning: 1, info: 2 };

@Component({
  selector: 'app-what-if-tab',
  imports: [TranslatePipe, RouterLink, AccessUserPickerComponent],
  templateUrl: './what-if-tab.component.html',
  styleUrl: './what-if-tab.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WhatIfTabComponent {
  private readonly access = inject(AccessService);
  private readonly language = inject(LanguageService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private nextId = 1;
  private request?: Subscription;
  private explainRequest?: Subscription;

  readonly roles = input.required<Role[]>();
  readonly groups = input.required<PermissionGroup[]>();
  readonly canSearchUsers = input(true);

  protected readonly types = ScenarioChangeTypes;
  protected readonly maxChanges = MaxScenarioChanges;
  protected readonly rows = signal<ScenarioRow[]>([this.newRow()]);
  protected readonly result = signal<SimulationResponse | null>(null);
  protected readonly simulated = signal<SimulateRequest | null>(null);
  protected readonly userNames = signal<Record<string, string>>({});
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly explanation = signal<string | null>(null);
  protected readonly explaining = signal(false);
  protected readonly explainError = signal<string | null>(null);
  protected readonly aiAvailable = this.access.aiAvailable;

  protected readonly changes = computed(() => this.rows().map((row) => this.toChange(row)));

  protected readonly canSimulate = computed(() => {
    const changes = this.changes();
    return changes.length > 0 && changes.every((change) => change !== null) && !this.loading();
  });

  protected readonly risks = computed<AccessRisk[]>(() =>
    [...(this.result()?.risks ?? [])].sort(
      (a, b) => SeverityOrder[a.severity] - SeverityOrder[b.severity],
    ),
  );

  protected needsUser(type: ScenarioChangeType): boolean {
    return type === 'AssignRole' || type === 'RemoveRole' || type === 'DeactivateUser';
  }

  protected needsRole(type: ScenarioChangeType): boolean {
    return type !== 'DeactivateUser';
  }

  protected needsPermission(type: ScenarioChangeType): boolean {
    return type === 'GrantPermission' || type === 'RevokePermission';
  }

  protected addRow(): void {
    this.rows.update((rows) =>
      rows.length < MaxScenarioChanges ? [...rows, this.newRow()] : rows,
    );
  }

  protected removeRow(id: number): void {
    this.rows.update((rows) => rows.filter((row) => row.id !== id));
  }

  protected setType(id: number, event: Event): void {
    const type = (event.target as HTMLSelectElement).value as ScenarioChangeType;
    this.patch(id, { type });
  }

  protected setUser(id: number, user: PickedUser | null): void {
    this.patch(id, { user });
  }

  protected setRole(id: number, event: Event): void {
    this.patch(id, { roleName: (event.target as HTMLSelectElement).value });
  }

  protected setPermission(id: number, event: Event): void {
    this.patch(id, { permission: (event.target as HTMLSelectElement).value });
  }

  protected simulate(): void {
    const changes = this.changes();

    if (!this.canSimulate() || changes.some((change) => change === null)) {
      return;
    }

    const request: SimulateRequest = { changes: changes as ScenarioChange[] };
    const names: Record<string, string> = {};

    for (const row of this.rows()) {
      if (row.user) {
        names[row.user.id] = row.user.fullName;
      }
    }

    this.request?.unsubscribe();
    this.resetResult();
    this.loading.set(true);

    this.request = this.access
      .simulate(request)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => {
          this.simulated.set(request);
          this.userNames.set(names);
          this.result.set(result);
        },
        error: (error: unknown) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected explain(): void {
    const request = this.simulated();

    if (!request || this.explaining()) {
      return;
    }

    this.explanation.set(null);
    this.explainError.set(null);
    this.explaining.set(true);

    this.explainRequest = this.access
      .explain({ language: this.language.current(), simulate: request })
      .pipe(
        finalize(() => this.explaining.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => this.explanation.set(response.explanation),
        error: (error: unknown) => this.explainError.set(getErrorMessage(error, this.translate)),
      });
  }

  protected clear(): void {
    this.request?.unsubscribe();
    this.loading.set(false);
    this.rows.set([this.newRow()]);
    this.resetResult();
  }

  protected userName(userId: string | null): string {
    return userId ? (this.userNames()[userId] ?? userId) : '';
  }

  private resetResult(): void {
    this.explainRequest?.unsubscribe();
    this.result.set(null);
    this.simulated.set(null);
    this.error.set(null);
    this.explanation.set(null);
    this.explainError.set(null);
    this.explaining.set(false);
  }

  private patch(id: number, changes: Partial<ScenarioRow>): void {
    this.rows.update((rows) => rows.map((row) => (row.id === id ? { ...row, ...changes } : row)));
  }

  private newRow(): ScenarioRow {
    return { id: this.nextId++, type: 'AssignRole', user: null, roleName: '', permission: '' };
  }

  private toChange(row: ScenarioRow): ScenarioChange | null {
    const userId = row.user?.id ?? '';
    const roleName = row.roleName;
    const permission = row.permission;

    switch (row.type) {
      case 'AssignRole':
      case 'RemoveRole':
        return userId && roleName ? { type: row.type, userId, roleName } : null;
      case 'GrantPermission':
      case 'RevokePermission':
        return roleName && permission ? { type: row.type, roleName, permission } : null;
      case 'DeleteRole':
        return roleName ? { type: 'DeleteRole', roleName } : null;
      case 'DeactivateUser':
        return userId ? { type: 'DeactivateUser', userId } : null;
    }
  }
}
