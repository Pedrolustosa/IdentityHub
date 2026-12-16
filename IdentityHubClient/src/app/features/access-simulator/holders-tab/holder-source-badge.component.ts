import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { PermissionAccessSource } from '../../../core/models/access.models';

@Component({
  selector: 'app-holder-source-badge',
  imports: [TranslatePipe, DatePipe],
  templateUrl: './holder-source-badge.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HolderSourceBadgeComponent {
  readonly source = input.required<PermissionAccessSource>();

  protected readonly isRole = computed(() => this.source().type === 'Role');
}
