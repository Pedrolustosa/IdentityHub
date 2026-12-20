import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AssistantChatRequest,
  AssistantChatResponse,
  ChatMessage,
} from '../models/assistant.models';
import { AppLanguage, LanguageService } from './language.service';

const MAX_HISTORY = 20;

@Injectable({ providedIn: 'root' })
export class AssistantService {
  private readonly http = inject(HttpClient);
  private readonly language = inject(LanguageService);
  private readonly config = inject(AppConfigService);

  private get baseUrl() {
    return this.config.apiUrl('/api/assistant');
  }

  chat(
    messages: ChatMessage[],
    language: AppLanguage = this.language.current(),
  ): Observable<AssistantChatResponse> {
    const history = messages.slice(-MAX_HISTORY);
    const firstUser = history.findIndex((message) => message.role === 'user');

    const request: AssistantChatRequest = {
      messages: history
        .slice(Math.max(firstUser, 0))
        .map(({ role, content }) => ({ role, content })),
      language,
    };

    return this.http.post<AssistantChatResponse>(`${this.baseUrl}/chat`, request);
  }
}
