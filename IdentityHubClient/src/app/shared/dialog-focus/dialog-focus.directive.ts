import { DOCUMENT } from '@angular/common';
import { DestroyRef, Directive, ElementRef, afterNextRender, inject } from '@angular/core';

const FOCUSABLE = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(',');

@Directive({
  selector: '[appDialogFocus]',
  host: {
    class: 'outline-none',
    tabindex: '-1',
    '(document:focusin)': 'keepInside($event)',
    '(document:keydown.tab)': 'wrap($event, false)',
    '(document:keydown.shift.tab)': 'wrap($event, true)',
  },
})
export class DialogFocusDirective {
  private readonly document = inject(DOCUMENT);
  private readonly dialog = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private opener: HTMLElement | null = null;

  constructor() {
    afterNextRender(() => {
      const active = this.document.activeElement;
      this.opener = active instanceof HTMLElement ? active : null;
      this.dialog.focus();
    });

    inject(DestroyRef).onDestroy(() => {
      if (this.opener?.isConnected) {
        this.opener.focus();
      }
    });
  }

  protected keepInside(event: Event): void {
    if (event.target instanceof Node && !this.dialog.contains(event.target)) {
      this.dialog.focus();
    }
  }

  protected wrap(event: Event, backwards: boolean): void {
    const items = [...this.dialog.querySelectorAll<HTMLElement>(FOCUSABLE)];
    const active = this.document.activeElement;
    const edge = backwards ? items[0] : items[items.length - 1];
    const atEdge = active === edge || (backwards && active === this.dialog);

    if (items.length > 0 && !atEdge && this.dialog.contains(active)) {
      return;
    }

    event.preventDefault();
    (backwards ? items[items.length - 1] : items[0])?.focus();
  }
}
