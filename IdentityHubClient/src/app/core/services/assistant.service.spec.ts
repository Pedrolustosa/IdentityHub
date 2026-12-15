import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { provideTestTranslate } from '../../../testing/test-translate';
import { expectRequest } from '../../../testing/test-utils';
import { ChatMessage } from '../models/assistant.models';
import { AssistantService } from './assistant.service';

describe('AssistantService', () => {
  useTestEnvironment();

  let service: AssistantService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase(), provideTestTranslate()] });
    service = TestBed.inject(AssistantService);
  });

  it('chat_SendsMessagesInTheCurrentLanguageWithoutToolDetails', () => {
    service.chat([{ role: 'user', content: 'Hi', toolsUsed: ['search_users'] }]).subscribe();

    expect(expectRequest('POST', '/api/assistant/chat').request.body).toEqual({
      messages: [{ role: 'user', content: 'Hi' }],
      language: 'pt',
    });
  });

  it('chat_WithLongHistory_KeepsTheLatestMessagesStartingFromTheUser', () => {
    const history: ChatMessage[] = Array.from({ length: 25 }, (_, index) => ({
      role: index % 2 === 0 ? 'user' : 'assistant',
      content: `message ${index}`,
    }));

    service.chat(history, 'en').subscribe();

    const { messages } = expectRequest('POST', '/api/assistant/chat').request.body;
    expect(messages).toHaveLength(19);
    expect(messages[0]).toEqual({ role: 'user', content: 'message 6' });
    expect(messages.at(-1)).toEqual({ role: 'user', content: 'message 24' });
  });
});
