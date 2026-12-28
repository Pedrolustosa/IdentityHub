import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectRequest,
  expectScrollRegion,
  failWith,
  get,
  render,
  respond,
  setupComponentTest,
  textOf,
} from '../../../../testing/test-utils';
import { AssistantComponent } from './assistant.component';

const CHAT = '/api/assistant/chat';
const SUGGESTION = 'assistant.suggestions.activeAdmins';

describe('AssistantComponent', () => {
  useTestEnvironment();

  function setup() {
    setupComponentTest();
    return render(AssistantComponent);
  }

  it('conversation_CanBeScrolledWithTheKeyboard', () => {
    expectScrollRegion(setup(), 'assistant.conversation');
  });

  it('enter_SendsTheMessageAndShowsTheReply', () => {
    const fixture = setup();
    const input = get<HTMLTextAreaElement>(fixture, '#assistant-input');
    input.value = '  Quem entrou hoje?  ';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    fixture.detectChanges();

    const request = expectRequest('POST', CHAT);
    expect(request.request.body.messages).toEqual([{ role: 'user', content: 'Quem entrou hoje?' }]);
    expect(textOf(fixture)).toContain('assistant.thinking');
    request.flush({ reply: 'Ana entrou.', toolsUsed: ['search_audit'] });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Ana entrou.');
    expect(textOf(fixture)).toContain('search_audit');
    clickButton(fixture, 'assistant.newConversation');
    expect(textOf(fixture)).not.toContain('Ana entrou.');
  });

  it('failure_AllowsSendingAgain', () => {
    const fixture = setup();
    clickButton(fixture, SUGGESTION);
    failWith(expectRequest('POST', CHAT), 500);
    fixture.detectChanges();

    clickButton(fixture, 'assistant.resend');
    respond(fixture, 'POST', CHAT, { reply: 'Agora sim.', toolsUsed: [] });

    expect(textOf(fixture)).toContain('Agora sim.');
    expect(buttons(fixture, 'assistant.resend')).toHaveLength(0);
  });

  it('disabled_ExplainsThatTheAssistantIsOff', () => {
    const fixture = setup();
    clickButton(fixture, SUGGESTION);
    failWith(expectRequest('POST', CHAT), 503, { code: 'ai_disabled' });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('assistant.disabled.title');
  });
});
