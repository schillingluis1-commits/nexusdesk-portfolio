import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem';

/** Minimum password length; must match the backend's Identity options. */
export const PASSWORD_MIN_LENGTH = 12;

@Component({
  selector: 'app-register-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="auth-page">
      <section class="card auth-card" aria-labelledby="register-title">
        <header>
          <span class="brand">NexusDesk</span>
          <h1 id="register-title">Create your organization</h1>
          <p>You'll be its owner and can invite your team later.</p>
        </header>

        <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          @if (error()) {
            <div class="alert" role="alert">{{ error() }}</div>
          }

          <div class="field">
            <label for="organizationName">Organization name</label>
            <input id="organizationName" formControlName="organizationName" autocomplete="organization" required
                   [attr.aria-invalid]="showError('organizationName')" />
            @if (showError('organizationName')) {
              <span class="field-error">Enter your organization's name.</span>
            }
          </div>

          <div class="field">
            <label for="displayName">Your name</label>
            <input id="displayName" formControlName="displayName" autocomplete="name" required
                   [attr.aria-invalid]="showError('displayName')" />
            @if (showError('displayName')) {
              <span class="field-error">Enter your name.</span>
            }
          </div>

          <div class="field">
            <label for="email">Work email</label>
            <input id="email" type="email" formControlName="email" autocomplete="email" required
                   [attr.aria-invalid]="showError('email')" />
            @if (showError('email')) {
              <span class="field-error">Enter a valid email address.</span>
            }
          </div>

          <div class="field">
            <label for="password">Password</label>
            <input id="password" type="password" formControlName="password" autocomplete="new-password" required
                   aria-describedby="password-hint" [attr.aria-invalid]="showError('password')" />
            <span id="password-hint" class="field-hint">
              At least {{ minLength }} characters. A short sentence is easy to remember and hard to guess.
            </span>
            @if (showError('password')) {
              <span class="field-error">Use at least {{ minLength }} characters.</span>
            }
          </div>

          <button class="btn btn-primary" type="submit" [disabled]="submitting()">
            {{ submitting() ? 'Creating…' : 'Create organization' }}
          </button>
        </form>

        <p class="auth-switch">Already have an account? <a routerLink="/login">Sign in</a></p>
      </section>
    </main>
  `,
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly minLength = PASSWORD_MIN_LENGTH;
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    organizationName: ['', [Validators.required, Validators.maxLength(200)]],
    displayName: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH)]],
  });

  protected showError(control: keyof typeof this.form.controls): boolean {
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
      await this.auth.register(this.form.getRawValue());
      await this.router.navigateByUrl('/');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.submitting.set(false);
    }
  }
}
