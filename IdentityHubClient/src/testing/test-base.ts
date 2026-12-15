import { HttpInterceptorFn, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { EnvironmentProviders, Provider, provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Params, convertToParamMap, provideRouter } from '@angular/router';
import { ToastrService } from 'ngx-toastr';
import { FakeStorage } from './fake-storage';

type Providers = (Provider | EnvironmentProviders)[];

export function provideTestBase(...interceptors: HttpInterceptorFn[]): Providers {
  return [
    provideZonelessChangeDetection(),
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
