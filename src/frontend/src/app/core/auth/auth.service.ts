import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { LoginRequest, Me, RegisterRequest } from './auth.models';

const API = '/api/v1/auth';

/**
 * Session state of the app. The session itself is an HttpOnly cookie the browser manages;
 * this service only knows *who* is signed in, never a token.
 * CSRF: Angular's HttpClient copies the XSRF-TOKEN cookie into the X-XSRF-TOKEN header automatically.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly currentUser = signal<Me | null>(null);
  private readonly serverUnavailable = signal(false);

  readonly me = this.currentUser.asReadonly();
  readonly isAuthenticated = computed(() => this.currentUser() !== null);
  /** Owners and admins: company settings and the audit log (the API enforces this too). */
  readonly canManageOrganization = computed(() => ['Owner', 'Admin'].includes(this.currentUser()?.role ?? ''));
  /** True when the API could not be reached on startup; the app shows a banner instead of a blank page. */
  readonly unavailable = this.serverUnavailable.asReadonly();

  /**
   * Called once on startup: gets a CSRF token and restores an existing session, if any.
   * Never throws: a failing app initializer would abort bootstrap and leave a blank page.
   */
  async init(): Promise<void> {
    try {
      await firstValueFrom(this.http.get<void>(`${API}/antiforgery`));
      this.currentUser.set(await firstValueFrom(this.http.get<Me>(`${API}/me`)));
      this.serverUnavailable.set(false);
    } catch (error) {
      this.currentUser.set(null);
      this.serverUnavailable.set(!(error instanceof HttpErrorResponse && error.status === 401));
    }
  }

  async register(request: RegisterRequest): Promise<Me> {
    const me = await firstValueFrom(this.http.post<Me>(`${API}/register`, request));
    this.currentUser.set(me);
    return me;
  }

  async login(request: LoginRequest): Promise<Me> {
    const me = await firstValueFrom(this.http.post<Me>(`${API}/login`, request));
    this.currentUser.set(me);
    return me;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post<void>(`${API}/logout`, {}));
    } finally {
      this.currentUser.set(null);
    }
  }

  /** Forget the user locally, e.g. after the server answered 401 (session expired). */
  clearSession(): void {
    this.currentUser.set(null);
  }
}
