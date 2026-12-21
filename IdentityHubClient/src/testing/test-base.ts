import { HttpInterceptorFn, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { EnvironmentProviders, Provider, provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Params, convertToParamMap, provideRouter } from '@angular/router';
import { ToastrService } from 'ngx-toastr';
import { afterEach, beforeEach, vi } from 'vitest';
import { AppConfigService } from '../app/core/services/app-config.service';
import { FakeBroadcastChannel } from './fake-broadcast-channel';
import { FakeStorage } from './fake-storage';

type Providers = (Provider | EnvironmentProviders)[];

export const TEST_API_URL = 'https://localhost:5001';

export function provideTestAppConfig(apiUrl = TEST_API_URL): Provider {
  return {
    provide: AppConfigService,
    useFactory: () => {
      const config = new AppConfigService();
      config.useForTests(apiUrl);
      return config;
    },
  };
}

export function provideTestBase(...interceptors: HttpInterceptorFn[]): Providers {
  return [
    provideZonelessChangeDetection(),
    provideTestAppConfig(),
    provideRouter([]),
    provideHttpClient(withInterceptors(interceptors)),
    provideHttpClientTesting(),
  ];
}

export function createToastrSpy() {
  return { success: vi.fn(), info: vi.fn(), warning: vi.fn(), error: vi.fn() };
}

export function provideToastrSpy(spy: ReturnType<typeof createToastrSpy>): Provider {
  return { provide: ToastrService, useValue: spy };
}

export function provideQueryParams(params: Params): Provider {
  return {
    provide: ActivatedRoute,
    useValue: { snapshot: { queryParamMap: convertToParamMap(params) } },
  };
}

export function useTestEnvironment(): void {
  beforeEach(() => {
    vi.stubGlobal('localStorage', new FakeStorage());
    FakeBroadcastChannel.reset();
    vi.stubGlobal('BroadcastChannel', FakeBroadcastChannel);
    vi.stubGlobal(
      'matchMedia',
      vi.fn(() => ({ matches: false, addEventListener: vi.fn(), removeEventListener: vi.fn() })),
    );
  });

  afterEach(() => {
    try {
      TestBed.inject(HttpTestingController, null)?.verify();
    } finally {
      TestBed.resetTestingModule();
      vi.useRealTimers();
      vi.restoreAllMocks();
      vi.unstubAllGlobals();
    }
  });
}
