export type OidcClientType = 'Public' | 'Confidential';

export type OidcConsentType = 'Explicit' | 'Implicit';

export const OidcScopeNames = ['openid', 'profile', 'email', 'roles', 'offline_access'] as const;

export const OidcMaxUris = 10;

export interface OidcClient {
  id: string;
  clientId: string;
  displayName: string;
  type: OidcClientType;
  consentType: OidcConsentType;
  redirectUris: string[];
  postLogoutRedirectUris: string[];
  allowedScopes: string[];
}

export interface OidcClientDetail {
  client: OidcClient;
  issuer: string;
  discoveryUrl: string;
}

export interface CreateOidcClientRequest {
  clientId: string;
  displayName: string;
  type: OidcClientType;
  consentType: OidcConsentType;
  redirectUris: string[];
  postLogoutRedirectUris: string[];
  allowedScopes: string[];
}

export type UpdateOidcClientRequest = Omit<CreateOidcClientRequest, 'clientId' | 'type'>;

export interface OidcClientSecretResponse {
  client: OidcClient;
  secret: string | null;
}

export interface OidcKey {
  id: string;
  type: 'Signing' | 'Encryption';
  createdAt: string;
  status: 'Active' | 'Retained';
  retiredAt: string | null;
}

export interface OidcKeys {
  keys: OidcKey[];
  retentionDays: number;
}

export interface OidcScope {
  name: string;
  displayName: string;
  description: string;
}

export interface AuthorizeInfo {
  clientId: string;
  clientName: string;
  scopes: OidcScope[];
  consentRequired: boolean;
}

export interface OidcAuthorization {
  id: string;
  clientId: string;
  clientName: string;
  scopes: string[];
  createdAt: string | null;
}

export function isValidRedirectUri(value: string): boolean {
  if (!value || value !== value.trim() || value.includes('*') || value.includes('#')) {
    return false;
  }

  let url: URL;

  try {
    url = new URL(value);
  } catch {
    return false;
  }

  if (url.username || url.password) {
    return false;
  }

  if (url.protocol === 'https:') {
    return url.hostname.length > 0;
  }

  return url.protocol === 'http:' && (url.hostname === 'localhost' || url.hostname === '127.0.0.1');
}
