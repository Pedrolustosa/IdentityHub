import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectNoRequest, expectRequest } from '../../../testing/test-utils';
import { AvatarService } from './avatar.service';

const IMAGE = new Blob(['fake'], { type: 'image/webp' });

describe('AvatarService', () => {
  useTestEnvironment();

  let service: AvatarService;

  beforeEach(() => {
    vi.stubGlobal(
      'URL',
      Object.assign(class extends URL {}, { createObjectURL: () => 'blob:fake' }),
    );
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(AvatarService);
  });

  it('get_SameVersionTwice_DownloadsOnce', () => {
    const onUrl = vi.fn();
    service.get('user-1', 3).subscribe(onUrl);
    expectRequest('GET', '/api/users/user-1/avatar?v=3').flush(IMAGE);

    service.get('user-1', 3).subscribe(onUrl);

    expectNoRequest('/api/users/user-1/avatar');
    expect(onUrl).toHaveBeenCalledTimes(2);
  });

  it('invalidate_DownloadsAgain', () => {
    const onUrl = vi.fn();
    service.get('user-1', 3).subscribe(onUrl);
    expectRequest('GET', '/api/users/user-1/avatar?v=3').flush(IMAGE);

    service.invalidate('user-1');
    service.get('user-1', 3).subscribe(onUrl);
    expectRequest('GET', '/api/users/user-1/avatar?v=3').flush(IMAGE);

    expect(onUrl).toHaveBeenCalledTimes(2);
  });

  it('upload_PutsTheFileAsFormData', () => {
    service.upload(IMAGE).subscribe();

    const body = expectRequest('PUT', '/api/users/me/avatar').request.body as FormData;

    expect((body.get('file') as File).name).toBe('avatar.webp');
  });

  it('remove_DeletesTheAvatar', () => {
    const done = vi.fn();
    service.remove().subscribe(done);

    expectRequest('DELETE', '/api/users/me/avatar').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
