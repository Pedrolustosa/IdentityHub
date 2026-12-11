import type { AppLanguage } from '../services/language.service';

export type ChatRole = 'user' | 'assistant';

export interface ChatMessage {
  role: ChatRole;
  content: string;
  toolsUsed?: string[];
}

export interface AssistantChatRequest {
  messages: { role: ChatRole; content: string }[];
  language: AppLanguage;
}

export interface AssistantChatResponse {
  reply: string;
  toolsUsed: string[];
}
