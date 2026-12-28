import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ApplicationRef, EnvironmentProviders, Provider, Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { vi } from 'vitest';
import { AuthResponse } from '../app/core/models/auth.models';
import { Permission, TemporaryGrant } from '../app/core/models/role.models';
import { AppConfigService } from '../app/core/services/app-config.service';
import { PermissionService } from '../app/core/services/permission.service';
import { TokenStorageService } from '../app/core/services/token-storage.service';
import { buildAuthResponse } from './fixtures';
import { TEST_API_URL, createToastrSpy, provideTestBase, provideToastrSpy } from './test-base';
import { provideTestTranslate } from './test-translate';

export function api(path: string): string {
  try {
    return TestBed.inject(AppConfigService).apiUrl(path);
  } catch {
    return `${TEST_API_URL}${path.startsWith('/') ? path : `/${path}`}`;
  }
}

export async function flushAll(): Promise<void> {
  TestBed.tick();
  await TestBed.inject(ApplicationRef).whenStable();
}

export function expectRequest(method: string, path: string): TestRequest {
  return TestBed.inject(HttpTestingController).expectOne(
    (request) => request.method === method && request.urlWithParams === api(path),
    `${method} ${path}`,
  );
}

export function expectNoRequest(path: string): void {
  TestBed.inject(HttpTestingController).expectNone((request) => request.url === api(path));
}

export function failWith(
  request: TestRequest,
  status: number,
  body: object | null = null,
  headers: Record<string, string> = {},
): void {
  request.flush(body, { status, statusText: `Status ${status}`, headers });
}

export function signIn(overrides: Partial<AuthResponse> = {}): AuthResponse {
  const response = buildAuthResponse(overrides);
  TestBed.inject(TokenStorageService).save(response);
  return response;
}

export function flushPermissions(
  permissions: Permission[],
  options: { isAdmin?: boolean; temporaryGrants?: TemporaryGrant[] } = {},
): void {
  TestBed.tick();
  expectRequest('GET', '/api/users/me/permissions').flush({
    isAdmin: options.isAdmin ?? false,
    permissions,
    temporaryGrants: options.temporaryGrants ?? [],
  });
}

export function signInWith(
  permissions: Permission[],
  overrides: Partial<AuthResponse> = {},
  options: Parameters<typeof flushPermissions>[1] = {},
): void {
  signIn(overrides);
  TestBed.inject(PermissionService);
  flushPermissions(permissions, options);
}

export function spyOnNavigation() {
  const router = TestBed.inject(Router);

  return {
    navigate: vi.spyOn(router, 'navigate').mockResolvedValue(true),
    navigateByUrl: vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true),
  };
}

export function setupComponentTest(...providers: (Provider | EnvironmentProviders)[]) {
  const toastr = createToastrSpy();
  TestBed.configureTestingModule({
    providers: [provideTestBase(), provideTestTranslate(), provideToastrSpy(toastr), ...providers],
  });

  return { toastr, navigation: spyOnNavigation() };
}

export function render<T>(
  component: Type<T>,
  inputs: Record<string, unknown> = {},
): ComponentFixture<T> {
  const fixture = TestBed.createComponent(component);
  Object.entries(inputs).forEach(([name, value]) => fixture.componentRef.setInput(name, value));
  fixture.detectChanges();
  return fixture;
}

export function respond(
  fixture: ComponentFixture<unknown>,
  method: string,
  path: string,
  body: unknown,
): void {
  expectRequest(method, path).flush(body as object | null);
  fixture.detectChanges();
}

export function query<T extends HTMLElement>(
  fixture: ComponentFixture<unknown>,
  selector: string,
): T | null {
  return (fixture.nativeElement as HTMLElement).querySelector<T>(selector);
}

export function get<T extends HTMLElement>(
  fixture: ComponentFixture<unknown>,
  selector: string,
): T {
  const element = query<T>(fixture, selector);

  if (!element) {
    throw new Error(`Element not found: ${selector}`);
  }

  return element;
}

export function expectScrollRegion(fixture: ComponentFixture<unknown>, label: string): void {
  const region = get(fixture, `[role="region"][aria-label="${label}"]`);
  expect(region.getAttribute('tabindex')).toBe('0');
  expect(region.className).toMatch(/overflow-[xy]-auto/);
  expect(region.className).toContain('focus-visible:outline-2');
}

export function textOf(fixture: ComponentFixture<unknown>): string {
  return (fixture.nativeElement as HTMLElement).textContent ?? '';
}

export function buttons(
  fixture: ComponentFixture<unknown>,
  label: string,
  within = '',
): HTMLButtonElement[] {
  const root = fixture.nativeElement as HTMLElement;
  return [...root.querySelectorAll<HTMLButtonElement>(`${within} button`)].filter(
    (button) => button.textContent?.trim() === label,
  );
}

export function clickButton(fixture: ComponentFixture<unknown>, label: string, within = ''): void {
  const [button] = buttons(fixture, label, within);

  if (!button) {
    throw new Error(`Button not found: ${label}`);
  }

  button.click();
  fixture.detectChanges();
}

export function fill(fixture: ComponentFixture<unknown>, values: Record<string, string>): void {
  for (const [name, value] of Object.entries(values)) {
    const field = get<HTMLInputElement | HTMLSelectElement>(fixture, `[formControlName="${name}"]`);
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
  }

  fixture.detectChanges();
}

export function submit(fixture: ComponentFixture<unknown>, form = 'form'): void {
  get(fixture, form).dispatchEvent(new Event('submit'));
  fixture.detectChanges();
}
