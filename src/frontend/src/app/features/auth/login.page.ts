import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="auth-page">
      <section class="card auth-card" aria-labelledby="login-title">
        <header>
          <span class="brand">NexusDesk</span>
          <h1 id="login-title">Sign in</h1>
          <p>Welcome back. Sign in to your organization.</p>
        </header>

        <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          @if (error()) {
            <div class="alert" role="alert">{{ error() }}</div>
          }

          <div class="field">
            <label for="email">Email</label>
            <input id="email" type="email" formControlName="email" autocomplete="username" required
                   [attr.aria-invalid]="showError('email')" />
            @if (showError('email')) {
              <span class="field-error">Enter your email address.</span>
            }
          </div>

          <div class="field">
            <label for="password">Password</label>
            <input id="password" type="password" formControlName="password" autocomplete="current-password" required
                   [attr.aria-invalid]="showError('password')" />
            @if (showError('password')) {
              <span class="field-error">Enter your password.</span>
            }
          </div>

          <button class="btn btn-primary" type="submit" [disabled]="submitting()">
            {{ submitting() ? 'Signing in…' : 'Sign in' }}
          </button>
        </form>

        <p class="auth-switch">New to NexusDesk? <a routerLink="/register">Create an organization</a></p>
      </section>
    </main>
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Where to go after signing in; bound from the ?returnUrl= query parameter. */
  readonly returnUrl = input<string>();

  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected showError(control: 'email' | 'password'): boolean {
    const c = this.form.controls[control];
    return c.invalid && (c.touched || c.dirty);
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.error.set(null);
    try {
      await this.auth.login(this.form.getRawValue());
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.submitting.set(false);
    }
  }
}

/** Only allow in-app paths, so a crafted link can't redirect users to another site after login. */
export function safeReturnUrl(url: string | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') ? url : '/';
}
