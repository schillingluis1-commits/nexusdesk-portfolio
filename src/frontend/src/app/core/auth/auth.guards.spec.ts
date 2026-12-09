import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { authGuard, guestGuard } from './auth.guards';
import { AuthService } from './auth.service';

describe('auth guards', () => {
  const signedIn = signal(false);

  beforeEach(() => {
    signedIn.set(false);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { isAuthenticated: signedIn.asReadonly() } },
      ],
    });
  });

  const run = (guard: typeof authGuard, url = '/') =>
    TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );

  it('authGuard lets signed-in users through', () => {
    signedIn.set(true);

    expect(run(authGuard)).toBe(true);
  });

  it('authGuard sends anonymous users to /login with a return URL', () => {
    const result = run(authGuard, '/customers?page=2') as UrlTree;

    expect(TestBed.inject(Router).serializeUrl(result)).toBe('/login?returnUrl=%2Fcustomers%3Fpage%3D2');
  });

  it('guestGuard sends signed-in users to the app', () => {
    signedIn.set(true);

    const result = run(guestGuard) as UrlTree;

    expect(TestBed.inject(Router).serializeUrl(result)).toBe('/');
  });

  it('guestGuard lets anonymous users see login and registration', () => {
    expect(run(guestGuard)).toBe(true);
  });
});
