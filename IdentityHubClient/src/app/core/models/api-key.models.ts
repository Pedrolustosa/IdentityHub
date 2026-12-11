export type ApiKeyScope = 'ReadOnly' | 'FullAccess';

export type ApiKeyStatus = 'Active' | 'Expired' | 'Revoked';

export interface ApiKey {
  id: string;
  name: string;
  prefix: string;
  scope: ApiKeyScope;
  createdAt: string;
  expiresAt: string | null;
  lastUsedAt: string | null;
  lastUsedIp: string | null;
  status: ApiKeyStatus;
}

export interface CreateApiKeyRequest {
  name: string;
  scope: ApiKeyScope;
  expiresInDays: number | null;
}

export interface CreateApiKeyResponse {
  apiKey: ApiKey;
  key: string;
}
