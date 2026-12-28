import { EnvironmentProviders, Provider } from '@angular/core';
import {
  TranslateLoader,
  TranslationObject,
  provideTranslateLoader,
  provideTranslateService,
} from '@ngx-translate/core';
import { Observable, of } from 'rxjs';
import { AppLanguage } from '../app/core/services/language.service';

export const TEST_TRANSLATIONS: Record<AppLanguage, TranslationObject> = {
  pt: {
    greeting: 'Olá, {{name}}',
    toast: {
      genericError: 'Algo falhou',
      networkError: 'Sem conexão',
      languageChanged: 'Idioma: {{language}}',
    },
    errors: {
      generic: 'Erro genérico',
      network: 'Servidor inacessível',
      unauthorized: 'Não autenticado',
      forbidden: 'Sem permissão',
      notFound: 'Não encontrado',
      conflict: 'Conflito',
      validation: 'Dados inválidos',
      tooManyRequests: 'Muitas tentativas',
      rateLimited: 'Aguarde {{seconds}} segundos',
      passwordChangeRequired: 'Altere sua senha',
      roleNotAllowed: 'Perfil não permitido',
      auditUnavailable: 'Auditoria indisponível',
      sessionRevoked: 'Sessão encerrada',
      sessionValidationUnavailable: 'Validação indisponível',
      privilegeEscalation: 'Escalada de privilégio bloqueada',
      adminAccountRestricted: 'Conta Admin restrita',
      invalidRole: 'Este perfil não existe.',
      loginTemporarilyBlocked: 'Bloqueado por {{minutes}} min',
      registrationClosed: 'Cadastro fechado',
      codes: {
        self_deactivation: 'Não é possível desativar a própria conta',
        request_too_large: 'Envio grande demais',
        upstream_unavailable: 'Serviço indisponível',
      },
    },
    holders: {
      source: {
        role: 'Perfil: {{role}}',
        temporary: 'Temporário até {{until}}',
      },
    },
    audit: {
      status: {
        verified: 'Íntegra em {{date}}',
        brokenAt: 'Registro {{sequence}}',
        brokenReason: 'Motivo: {{reason}}',
        writeFailures: 'Falhas: {{count}}',
        lastWriteFailure: 'Última falha: {{date}}',
      },
    },
    support: { correlationId: 'Código de suporte: {{id}}' },
    security: { revokeAll: { word: 'REVOGAR' } },
  },
  en: {
    greeting: 'Hello, {{name}}',
    toast: {
      genericError: 'Something failed',
      networkError: 'No connection',
      languageChanged: 'Language: {{language}}',
    },
    errors: {
      generic: 'Generic error',
      network: 'Server unreachable',
      unauthorized: 'Not authenticated',
      forbidden: 'No permission',
      notFound: 'Not found',
      conflict: 'Conflict',
      validation: 'Invalid data',
      tooManyRequests: 'Too many attempts',
      rateLimited: 'Wait {{seconds}} seconds',
      passwordChangeRequired: 'Change your password',
      roleNotAllowed: 'Role not allowed',
      auditUnavailable: 'Audit unavailable',
      sessionRevoked: 'Session ended',
      sessionValidationUnavailable: 'Validation unavailable',
      privilegeEscalation: 'Privilege escalation blocked',
      adminAccountRestricted: 'Admin account restricted',
      invalidRole: 'This role does not exist.',
      loginTemporarilyBlocked: 'Blocked for {{minutes}} min',
      registrationClosed: 'Registration closed',
      codes: {
        self_deactivation: 'You cannot deactivate your own account',
        request_too_large: 'Upload too large',
        upstream_unavailable: 'Service unavailable',
      },
    },
    holders: {
      source: {
        role: 'Role: {{role}}',
        temporary: 'Temporary until {{until}}',
      },
    },
    audit: {
      status: {
        verified: 'Intact on {{date}}',
        brokenAt: 'Record {{sequence}}',
        brokenReason: 'Reason: {{reason}}',
        writeFailures: 'Failures: {{count}}',
        lastWriteFailure: 'Last failure: {{date}}',
      },
    },
    support: { correlationId: 'Support code: {{id}}' },
    security: { revokeAll: { word: 'REVOKE' } },
  },
};

class FakeTranslateLoader implements TranslateLoader {
  getTranslation(lang: string): Observable<TranslationObject> {
    return of(TEST_TRANSLATIONS[lang as AppLanguage] ?? {});
  }
}

export function provideTestTranslate(
  lang: AppLanguage = 'pt',
): (Provider | EnvironmentProviders)[] {
  return [
    provideTranslateService({
      loader: provideTranslateLoader(FakeTranslateLoader),
      lang,
      fallbackLang: 'en',
    }),
  ];
}
