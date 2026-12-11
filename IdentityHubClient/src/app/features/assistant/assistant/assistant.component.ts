import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Subscription, finalize } from 'rxjs';
import { ChatMessage } from '../../../core/models/assistant.models';
import { AssistantService } from '../../../core/services/assistant.service';
import { getErrorMessage } from '../../../core/utils/api-error';

interface ChatError {
  disabled: boolean;
  message: string;
}

const MAX_LENGTH = 2000;

@Component({
  selector: 'app-assistant',
  imports: [TranslatePipe],
  templateUrl: './assistant.component.html',
  styleUrl: './assistant.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AssistantComponent {
  private readonly service = inject(AssistantService);
  private readonly translate = inject(TranslateService);
  private readonly scrollArea = viewChild<ElementRef<HTMLElement>>('scrollArea');
  private request: Subscription | null = null;

  protected readonly maxLength = MAX_LENGTH;
  protected readonly suggestions = ['failedLogins', 'activeAdmins', 'inactiveUsers', 'roleChanges'];

  protected readonly messages = signal<ChatMessage[]>([]);
  protected readonly draft = signal('');
  protected readonly sending = signal(false);
  protected readonly error = signal<ChatError | null>(null);

  protected readonly remaining = computed(() => MAX_LENGTH - this.draft().length);
  protected readonly canSend = computed(() => !this.sending() && this.draft().trim().length > 0);
  protected readonly canResend = computed(() => {
    const messages = this.messages();
    return !this.sending() && messages.length > 0 && messages[messages.length - 1].role === 'user';
  });

  constructor() {
    afterRenderEffect(() => {
      this.messages();
      this.sending();
      this.error();

      const element = this.scrollArea()?.nativeElement;

      if (element) {
        element.scrollTop = element.scrollHeight;
      }
    });

    inject(DestroyRef).onDestroy(() => this.request?.unsubscribe());
  }

  protected onInput(value: string): void {
    this.draft.set(value.slice(0, MAX_LENGTH));
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing) {
      return;
    }

    event.preventDefault();
    this.send();
  }

  protected send(): void {
    const content = this.draft().trim();

    if (!content || this.sending()) {
      return;
    }

    this.draft.set('');
    this.messages.update((messages) => [...messages, { role: 'user', content }]);
    this.submit();
  }

  protected ask(suggestion: string): void {
    this.draft.set(this.translate.instant(`assistant.suggestions.${suggestion}`));
    this.send();
  }

  protected resend(): void {
    if (this.canResend()) {
      this.submit();
    }
  }

  protected newConversation(): void {
    this.request?.unsubscribe();
    this.request = null;
    this.sending.set(false);
    this.messages.set([]);
    this.draft.set('');
    this.error.set(null);
  }

  private submit(): void {
    this.error.set(null);
    this.sending.set(true);

    this.request = this.service
      .chat(this.messages())
      .pipe(finalize(() => this.sending.set(false)))
      .subscribe({
        next: (response) =>
          this.messages.update((messages) => [
            ...messages,
            { role: 'assistant', content: response.reply, toolsUsed: response.toolsUsed },
          ]),
        error: (error: unknown) =>
          this.error.set({
            disabled: error instanceof HttpErrorResponse && error.error?.code === 'ai_disabled',
            message: getErrorMessage(error, this.translate),
          }),
      });
  }
}
