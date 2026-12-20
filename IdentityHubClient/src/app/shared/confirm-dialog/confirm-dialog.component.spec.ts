import { useTestEnvironment } from '../../../testing/test-base';
import { clickButton, get, render, setupComponentTest, textOf } from '../../../testing/test-utils';
import { ConfirmDialogComponent } from './confirm-dialog.component';

describe('ConfirmDialogComponent', () => {
  useTestEnvironment();

  function setup(inputs: Record<string, unknown> = {}) {
    setupComponentTest();
    const fixture = render(ConfirmDialogComponent, {
      title: 'A title',
      message: 'A message',
      ...inputs,
    });
    const confirmed = vi.fn();
    const cancelled = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    return { fixture, confirmed, cancelled };
  }

  it('open_ShowsTitleAndMessage', () => {
    const { fixture } = setup();

    expect(textOf(fixture)).toContain('A title');
    expect(textOf(fixture)).toContain('A message');
  });

  it('confirm_EmitsOnlyConfirmed', () => {
    const { fixture, confirmed, cancelled } = setup({ confirmLabel: 'Delete' });

    clickButton(fixture, 'Delete');

    expect(confirmed).toHaveBeenCalledOnce();
    expect(cancelled).not.toHaveBeenCalled();
  });

  it('backdropClick_Cancels', () => {
    const { fixture, confirmed, cancelled } = setup();

    get<HTMLElement>(fixture, '[role="presentation"]').click();

    expect(cancelled).toHaveBeenCalledOnce();
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('clickInsideTheDialog_DoesNotCancelOrPreventDefault', () => {
    const { fixture, cancelled } = setup();
    const event = new MouseEvent('click', { bubbles: true, cancelable: true });

    get<HTMLElement>(fixture, '[role="dialog"]').dispatchEvent(event);

    expect(cancelled).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });

  it('escapeKey_Cancels', () => {
    const { confirmed, cancelled } = setup();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(cancelled).toHaveBeenCalledOnce();
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('busy_BlocksConfirmAndCancel', () => {
    const { fixture, confirmed, cancelled } = setup({ busy: true });

    get(fixture, '[role="dialog"]')
      .querySelectorAll('button')
      .forEach((button) => button.click());
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(confirmed).not.toHaveBeenCalled();
    expect(cancelled).not.toHaveBeenCalled();
  });
});
