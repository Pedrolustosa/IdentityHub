import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { VALID_PASSWORD } from '../../../testing/fixtures';
import {
  createToastrSpy,
  provideTestBase,
  provideToastrSpy,
  useTestEnvironment,
} from '../../../testing/test-base';
import { provideTestTranslate } from '../../../testing/test-translate';
import { NotificationService } from './notification.service';

const METHODS = ['success', 'info', 'warning', 'error'] as const;

describe('NotificationService', () => {
  useTestEnvironment();

  let toastr: ReturnType<typeof createToastrSpy>;
  let service: NotificationService;

  beforeEach(() => {
    toastr = createToastrSpy();
    TestBed.configureTestingModule({
      providers: [provideTestBase(), provideTestTranslate(), provideToastrSpy(toastr)],
    });
    service = TestBed.inject(NotificationService);
  });

  it.each(METHODS)('%s_ShowsTheTranslatedMessageOnlyThere', (method) => {
    service[method]('greeting', { name: 'Ana' });

    expect(toastr[method].mock.calls.map(([message]) => message)).toEqual(['Olá, Ana']);
    METHODS.filter((other) => other !== method).forEach((other) =>
      expect(toastr[other]).not.toHaveBeenCalled(),
    );
  });

  it('fromError_WithoutConnection_ShowsTheNetworkMessage', () => {
    service.fromError(new HttpErrorResponse({ status: 0 }));

    expect(toastr.error.mock.calls[0][0]).toBe('Sem conexão');
  });

  it('fromError_WithKnownCode_ShowsItsTranslation', () => {
    service.fromError(new HttpErrorResponse({ status: 403, error: { code: 'role_not_allowed' } }));

    expect(toastr.error.mock.calls[0][0]).toBe('Perfil não permitido');
  });

  it('error_WithHttpError_ShowsTheSameMessageAsFromError', () => {
    service.error(new HttpErrorResponse({ status: 404 }));

    expect(toastr.error.mock.calls[0][0]).toBe('Não encontrado');
  });

  it('fromError_WithUnexpectedError_NeverShowsItsContents', () => {
    service.fromError(new Error(`password=${VALID_PASSWORD}`));

    expect(toastr.error.mock.calls[0][0]).toBe('Algo falhou');
  });

  it('fromError_WithServerError_NeverShowsTheResponseBody', () => {
    service.fromError(
      new HttpErrorResponse({ status: 500, error: { detail: 'token fake-refresh' } }),
    );

    expect(toastr.error.mock.calls[0][0]).toBe('Erro genérico');
  });
});
