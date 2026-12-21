import { ComponentFixture } from '@angular/core/testing';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  get,
  query,
  render,
  setupComponentTest,
  submit,
} from '../../../../testing/test-utils';
import { RevokeAllDialogComponent } from './revoke-all-dialog.component';

const WORD = '#revoke-all-word';

describe('RevokeAllDialogComponent', () => {
  useTestEnvironment();

  function setup(inputs: Record<string, unknown> = {}) {
    setupComponentTest();
    const fixture = render(RevokeAllDialogComponent, inputs);
    const confirmed = vi.fn();
    const cancelled = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    return { fixture, confirmed, cancelled };
  }

  function type(fixture: ComponentFixture<unknown>, value: string): void {
    const field = get<HTMLInputElement>(fixture, WORD);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function confirmButton(fixture: ComponentFixture<unknown>): HTMLButtonElement {
    return buttons(fixture, 'security.revokeAll.confirm')[0];
  }

  it('firstStep_WarnsThatEveryApiKeyIsRevoked', () => {
    const { fixture } = setup();

    expect(query(fixture, '[data-testid="revoke-all-api-keys-warning"]')?.textContent).toContain(
      'security.revokeAll.apiKeys',
    );
  });

  it('confirm_NeedsTheSecondStepAndTheExactWord', () => {
    const { fixture, confirmed } = setup();
    expect(query(fixture, WORD)).toBeNull();

    submit(fixture);
    expect(confirmed).not.toHaveBeenCalled();
    expect(confirmButton(fixture).disabled).toBe(true);

    for (const wrong of ['', 'revogar', 'REVOGA']) {
      type(fixture, wrong);
      submit(fixture);
      expect(confirmButton(fixture).disabled).toBe(true);
    }

    expect(confirmed).not.toHaveBeenCalled();
    type(fixture, 'REVOGAR');
    expect(confirmButton(fixture).disabled).toBe(false);
    submit(fixture);

    expect(confirmed).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('keepCurrent_WhenUnchecked_IsSentAsFalse', () => {
    const { fixture, confirmed } = setup();
    const checkbox = get<HTMLInputElement>(fixture, '[name="keepCurrent"]');
    checkbox.checked = false;
    checkbox.dispatchEvent(new Event('change'));
    submit(fixture);
    type(fixture, 'REVOGAR');
    submit(fixture);

    expect(confirmed).toHaveBeenCalledExactlyOnceWith(false);
  });

  it('cancel_EmitsUnlessBusy', () => {
    const { fixture, cancelled } = setup();
    clickButton(fixture, 'confirmDialog.cancel');
    expect(cancelled).toHaveBeenCalledOnce();

    fixture.componentRef.setInput('busy', true);
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(cancelled).toHaveBeenCalledOnce();
  });
});
