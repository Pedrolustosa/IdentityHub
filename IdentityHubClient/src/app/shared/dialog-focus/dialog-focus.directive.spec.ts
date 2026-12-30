import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { DialogFocusDirective } from './dialog-focus.directive';

@Component({
  imports: [DialogFocusDirective],
  template: `
    <button type="button" id="opener">Open</button>
    @if (open()) {
      <div appDialogFocus role="dialog" aria-label="Test">
        <button type="button" id="first">First</button>
        <button type="button" disabled>Disabled</button>
        <button type="button" id="last">Last</button>
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class HostComponent {
  readonly open = signal(false);
}

describe('DialogFocusDirective', () => {
  let fixture: ComponentFixture<HostComponent>;

  function element(selector: string): HTMLElement {
    return fixture.nativeElement.querySelector(selector) as HTMLElement;
  }

  function pressTab(shiftKey = false): KeyboardEvent {
    const event = new KeyboardEvent('keydown', {
      key: 'Tab',
      shiftKey,
      bubbles: true,
      cancelable: true,
    });
    (document.activeElement ?? document.body).dispatchEvent(event);
    return event;
  }

  async function setOpen(open: boolean): Promise<void> {
    fixture.componentInstance.open.set(open);
    await fixture.whenStable();
  }

  beforeEach(async () => {
    fixture = TestBed.createComponent(HostComponent);
    document.body.appendChild(fixture.nativeElement);
    await fixture.whenStable();
    element('#opener').focus();
    await setOpen(true);
  });

  afterEach(() => fixture.nativeElement.remove());

  it('open_MovesTheFocusToTheDialog', () => {
    expect(document.activeElement).toBe(element('[role="dialog"]'));
  });

  it('close_ReturnsTheFocusToTheOpener', async () => {
    await setOpen(false);

    expect(document.activeElement).toBe(element('#opener'));
  });

  it('tab_OnTheLastElement_WrapsToTheFirst', () => {
    element('#last').focus();

    expect(pressTab().defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(element('#first'));
  });

  it('shiftTab_OnTheFirstElementOrTheDialog_WrapsToTheLast', () => {
    expect(pressTab(true).defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(element('#last'));

    element('#first').focus();
    pressTab(true);
    expect(document.activeElement).toBe(element('#last'));
  });

  it('tab_InTheMiddle_KeepsTheBrowserBehavior', () => {
    element('#first').focus();

    expect(pressTab().defaultPrevented).toBe(false);
  });

  it('focusOutside_ComesBackToTheDialog', () => {
    element('#opener').focus();

    expect(document.activeElement).toBe(element('[role="dialog"]'));
  });
});
