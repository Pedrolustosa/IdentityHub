import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { AuthorizeInfo } from '../../../core/models/oidc.models';

@Component({
  selector: 'app-consent-card',
  imports: [TranslatePipe],
  templateUrl: './consent-card.component.html',
  styleUrl: './consent-card.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConsentCardComponent {
  readonly info = input.required<AuthorizeInfo>();
  readonly userName = input.required<string>();
  readonly userEmail = input.required<string>();
  readonly busy = input(false);

  readonly allowed = output<void>();
  readonly denied = output<void>();
  readonly notMe = output<void>();
}
