import { ActivatedRoute } from '@angular/router';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  expectRequest,
  failWith,
  get,
  render,
  setupComponentTest,
  textOf,
} from '../../../../testing/test-utils';
import { ConfirmEmailComponent } from './confirm-email.component';

const ENDPOINT = '/api/auth/confirm-email';

function provideFragment(fragment: string | null) {
  return { provide: ActivatedRoute, useValue: { snapshot: { fragment } } };
}

describe('ConfirmEmailComponent', () => {
  useTestEnvironment();

  function setup(fragment: string | null) {
    const context = setupComponentTest(provideFragment(fragment));
    const http = TestBed.inject(HttpTestingController);
    const order: string[] = [];
    context.navigation.navigate.mockImplementation(() => {
      order.push(
        http.match(() => true).length === 0 ? 'navigate-before-request' : 'navigate-after-request',
      );
      return Promise.resolve(true);
    });
    const fixture = render(ConfirmEmailComponent);
    return { ...context, fixture, order };
  }

  it('link_RemovesTheTokenFromTheAddressBeforeCallingTheApi', () => {
    const { fixture, navigation, order } = setup('userId=user-1&token=abc%2Fdef+ghi%3D');

    expect(navigation.navigate).toHaveBeenCalledOnce();
    const [commands, extras] = navigation.navigate.mock.calls[0];
    expect(commands).toEqual([]);
    expect(extras).toMatchObject({ replaceUrl: true });
    expect(order).toEqual(['navigate-before-request']);

    const request = expectRequest('POST', ENDPOINT);
    expect(request.request.body).toEqual({ userId: 'user-1', token: 'abc/def+ghi=' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('auth.confirmEmail.confirmed');
    expect(get(fixture, 'a[href="/login"]')).toBeTruthy();
  });

  it('link_WhileWaiting_ShowsTheConfirmingState', () => {
    const { fixture } = setup('userId=user-1&token=abc');

    expect(textOf(fixture)).toContain('auth.confirmEmail.confirming');
    expectRequest('POST', ENDPOINT).flush(null, { status: 204, statusText: 'No Content' });
  });

  it('failure_ShowsTheGenericErrorWithoutTheToken', () => {
    const { fixture } = setup('userId=user-1&token=secret-token');

    failWith(expectRequest('POST', ENDPOINT), 400, { code: 'invalid_confirmation_token' });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('auth.confirmEmail.failedHint');
    expect(textOf(fixture)).not.toContain('auth.confirmEmail.confirmed');
    expect(textOf(fixture)).not.toContain('secret-token');
  });

  it('rateLimited_ShowsTheWaitTime', () => {
    const { fixture } = setup('userId=user-1&token=abc');

    failWith(expectRequest('POST', ENDPOINT), 429, null, { 'Retry-After': '15' });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Aguarde 15 segundos');
  });

  it.each([null, '', 'userId=user-1', 'token=abc', 'userId=%20&token=abc'])(
    'missingData_%s_ShowsTheInvalidLinkWithoutCallingTheApi',
    (fragment) => {
      const { fixture } = setup(fragment);
      const http = TestBed.inject(HttpTestingController);

      expect(textOf(fixture)).toContain('auth.confirmEmail.invalidLink');
      expect(http.match(() => true)).toHaveLength(0);
    },
  );

  it('noFragment_DoesNotRewriteTheAddress', () => {
    const { navigation } = setup(null);

    expect(navigation.navigate).not.toHaveBeenCalled();
  });
});
