export const API_ORIGIN_TOKEN = '<API_ORIGIN>';

export const DOCUMENTED_CSP_DIRECTIVES = [
  "default-src 'self';",
  "script-src 'self';",
  "style-src 'self' 'unsafe-inline';",
  `connect-src 'self' ${API_ORIGIN_TOKEN};`,
  `img-src 'self' data: blob: ${API_ORIGIN_TOKEN};`,
  "font-src 'self';",
  "frame-ancestors 'none';",
  "base-uri 'self';",
  "object-src 'none';",
  "form-action 'self'",
] as const;

export const DOCUMENTED_CSP_BLOCK = DOCUMENTED_CSP_DIRECTIVES.join('\n');

export function contentSecurityPolicy(apiOrigin: string): string {
  return DOCUMENTED_CSP_DIRECTIVES.map((directive) =>
    directive.replaceAll(API_ORIGIN_TOKEN, apiOrigin),
  ).join(' ');
}
