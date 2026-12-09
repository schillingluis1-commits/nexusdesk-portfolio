import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';
import { AuthService } from './core/auth/auth.service';
import { sessionExpiredInterceptor } from './core/http/session-expired.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Query params like ?returnUrl= bind straight to component inputs.
    provideRouter(routes, withComponentInputBinding()),
    // XSRF protection is on by default: the XSRF-TOKEN cookie is sent back as X-XSRF-TOKEN.
    provideHttpClient(withFetch(), withInterceptors([sessionExpiredInterceptor])),
    // Restore the session before the first route is resolved, so guards know who is signed in.
    provideAppInitializer(() => inject(AuthService).init()),
  ],
};
