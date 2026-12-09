import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Me } from './auth.models';
import { AuthService } from './auth.service';

const ME: Me = {
  userId: 'u1',
  email: 'ada@example.com',
  displayName: 'Ada',
  role: 'Owner',
  tenant: { id: 't1', name: 'Acme', slug: 'acme', defaultCurrency: 'EUR' },
};

describe('AuthService', () => {
  let service: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  /** Lets pending promise continuations run so the next request is issued. */
  const flushMicrotasks = () => new Promise((resolve) => setTimeout(resolve));

  it('init fetches the CSRF token, then restores an existing session', async () => {
    const init = service.init();

    http.expectOne('/api/v1/auth/antiforgery').flush(null, { status: 204, statusText: 'No Content' });
    await flushMicrotasks();
    http.expectOne('/api/v1/auth/me').flush(ME);
    await init;

    expect(service.me()).toEqual(ME);
    expect(service.isAuthenticated()).toBe(true);
  });

  it('init treats 401 from /me as "not signed in"', async () => {
    const init = service.init();

    http.expectOne('/api/v1/auth/antiforgery').flush(null, { status: 204, statusText: 'No Content' });
    await flushMicrotasks();
    http.expectOne('/api/v1/auth/me').flush({ status: 401 }, { status: 401, statusText: 'Unauthorized' });
    await init;

    expect(service.isAuthenticated()).toBe(false);
    expect(service.unavailable()).toBe(false);
  });

  it('init does not throw when the API is down, but reports it', async () => {
    const init = service.init();

    http.expectOne('/api/v1/auth/antiforgery').flush(null, { status: 504, statusText: 'Gateway Timeout' });

    await expect(init).resolves.toBeUndefined();
    expect(service.isAuthenticated()).toBe(false);
    expect(service.unavailable()).toBe(true);
  });

  it('login stores the returned user', async () => {
    const login = service.login({ email: 'ada@example.com', password: 'secret' });

    const request = http.expectOne('/api/v1/auth/login');
    expect(request.request.method).toBe('POST');
    request.flush(ME);

    await expect(login).resolves.toEqual(ME);
    expect(service.me()).toEqual(ME);
  });

  it('logout clears the user even if the request fails', async () => {
    const login = service.login({ email: 'ada@example.com', password: 'secret' });
    http.expectOne('/api/v1/auth/login').flush(ME);
    await login;

    const logout = service.logout();
    http.expectOne('/api/v1/auth/logout').flush(null, { status: 500, statusText: 'Server Error' });

    await expect(logout).rejects.toBeTruthy();
    expect(service.isAuthenticated()).toBe(false);
  });
});
