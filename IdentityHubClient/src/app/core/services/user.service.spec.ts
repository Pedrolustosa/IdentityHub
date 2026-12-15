import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { buildUser } from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith } from '../../../testing/test-utils';
import { UserService } from './user.service';

describe('UserService', () => {
  useTestEnvironment();

  let service: UserService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(UserService);
  });

  it('getMe_ReturnsTheProfile', () => {
    const onUser = vi.fn();
    service.getMe().subscribe(onUser);

    expectRequest('GET', '/api/users/me').flush(buildUser());

    expect(onUser).toHaveBeenCalledWith(buildUser());
  });

  it('updateMe_PutsTheProfile', () => {
    const body = {
      fullName: 'Ana Nova',
      phoneNumber: null,
      currentPassword: null,
      newPassword: null,
    };
    service.updateMe(body).subscribe();

    expect(expectRequest('PUT', '/api/users/me').request.body).toEqual(body);
  });

  it('updateMe_WithProblemDetails_PropagatesStatusAndBody', () => {
    const problem = { title: 'Validation failed', status: 400, errors: { FullName: ['Required'] } };
    const onError = vi.fn<(error: HttpErrorResponse) => void>();
    service
      .updateMe({ fullName: '', phoneNumber: null, currentPassword: null, newPassword: null })
      .subscribe({ error: onError });

    failWith(expectRequest('PUT', '/api/users/me'), 400, problem);

    expect(onError.mock.calls[0][0].status).toBe(400);
    expect(onError.mock.calls[0][0].error).toEqual(problem);
  });
});
