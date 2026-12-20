import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  linkedSignal,
  viewChildren,
} from '@angular/core';
import { TranslatePipe } from '@ngx-translate/core';
import { LANGUAGE_OPTIONS, LanguageOption } from '../../core/models/language.models';
import { LanguageService } from '../../core/services/language.service';
import { NotificationService } from '../../core/services/notification.service';

@Component({
  selector: 'app-language-switcher',
  imports: [TranslatePipe],
  templateUrl: './language-switcher.component.html',
  styleUrl: './language-switcher.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LanguageSwitcherComponent {
  private readonly language = inject(LanguageService);
  private readonly notifications = inject(NotificationService);
  private readonly buttons = viewChildren<ElementRef<HTMLButtonElement>>('option');

  protected readonly options = LANGUAGE_OPTIONS;
  protected readonly current = this.language.current;

  private readonly selectedIndex = computed(() =>
    Math.max(
      this.options.findIndex((option) => option.code === this.current()),
      0,
    ),
  );

  protected readonly focusIndex = linkedSignal(() => this.selectedIndex());

  protected select(option: LanguageOption): void {
    if (option.code === this.current()) {
      return;
    }

    this.language.use(option.code);
    this.notifications.success('toast.languageChanged', { language: option.nativeName });
  }

  protected onKeydown(event: KeyboardEvent, index: number): void {
    const last = this.options.length - 1;
    let next: number;

    switch (event.key) {
      case 'ArrowRight':
      case 'ArrowDown':
        next = index === last ? 0 : index + 1;
        break;
      case 'ArrowLeft':
      case 'ArrowUp':
        next = index === 0 ? last : index - 1;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = last;
        break;
      default:
        return;
    }

    event.preventDefault();
    this.focusIndex.set(next);
    this.buttons()[next]?.nativeElement.focus();
  }
}
