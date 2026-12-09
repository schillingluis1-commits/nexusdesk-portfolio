import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CustomerDetail, CustomerKind, CustomerRequest } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { CustomersApi } from './customers.api';

/** Empty text fields are sent as null: the API stores "no value", not an empty string. */
const orNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/** Create (/customers/new) and edit (/customers/:id/edit) a customer's master data. */
@Component({
  selector: 'app-customer-form-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <h1>{{ id() ? 'Edit customer' : 'New customer' }}</h1>
    </header>

    @if (loadError()) {
      <p class="alert" role="alert">{{ loadError() }}</p>
    } @else if (id() && !loaded()) {
      <!-- Not editable before the data is there: a late load would overwrite what the user typed. -->
      <p class="muted">Loading customer…</p>
    } @else {
      <form class="card form" [formGroup]="form" (ngSubmit)="save()" novalidate>
        @if (saveError()) {
          <div class="alert" role="alert">
            {{ saveError() }}
            @if (outdated()) {
              <button type="button" class="btn btn-secondary" (click)="reload()">Load latest version</button>
            }
          </div>
        }

        <fieldset class="field">
          <legend>Type</legend>
          <div class="radio-row">
            <label><input type="radio" formControlName="kind" value="Company" /> Company</label>
            <label><input type="radio" formControlName="kind" value="Person" /> Person</label>
          </div>
        </fieldset>

        <div class="field">
          <label for="name">{{ form.controls.kind.value === 'Company' ? 'Company name' : 'Full name' }}</label>
          <input id="name" formControlName="name" required [attr.aria-invalid]="showError('name')" />
          @if (showError('name')) {
            <span class="field-error">Enter a name (at most 200 characters).</span>
          }
        </div>

        <div class="grid-2">
          <div class="field">
            <label for="email">Email</label>
            <input id="email" type="email" formControlName="email" [attr.aria-invalid]="showError('email')" />
            @if (showError('email')) {
              <span class="field-error">Enter a valid email address.</span>
            }
          </div>
          <div class="field">
            <label for="phone">Phone</label>
            <input id="phone" type="tel" formControlName="phone" />
          </div>
        </div>

        <div class="grid-2">
          @if (form.controls.kind.value === 'Company') {
            <div class="field">
              <label for="vatId">VAT ID</label>
              <input id="vatId" formControlName="vatId" placeholder="e.g. DE123456789" />
            </div>
          }
          <div class="field">
            <label for="language">Invoice language</label>
            <select id="language" formControlName="language">
              <option value="de">German</option>
              <option value="en">English</option>
            </select>
          </div>
        </div>

        <fieldset class="field">
          <legend>Billing address</legend>
          <div class="field">
            <label for="street">Street</label>
            <input id="street" formControlName="street" autocomplete="street-address" />
          </div>
          <div class="grid-3">
            <div class="field">
              <label for="postalCode">Postal code</label>
              <input id="postalCode" formControlName="postalCode" autocomplete="postal-code" />
            </div>
            <div class="field">
              <label for="city">City</label>
              <input id="city" formControlName="city" autocomplete="address-level2" />
            </div>
            <div class="field">
              <label for="country">Country</label>
              <input id="country" formControlName="country" maxlength="2" placeholder="DE"
                     aria-describedby="country-hint" [attr.aria-invalid]="showError('country')" />
              <span id="country-hint" class="field-hint">Two-letter code</span>
            </div>
          </div>
        </fieldset>

        <div class="actions">
          <button class="btn btn-primary" type="submit" [disabled]="saving() || loading()">
            {{ saving() ? 'Saving…' : id() ? 'Save changes' : 'Create customer' }}
          </button>
          <a class="btn btn-secondary" [routerLink]="id() ? ['/customers', id()] : '/customers'">Cancel</a>
        </div>
      </form>
    }
  `,
  styles: `
    .form {
      max-width: 48rem;
    }
    .radio-row {
      display: flex;
      gap: var(--space-6);
    }
    .radio-row label {
      font-weight: 400;
    }
  `,
})
export class CustomerFormPage implements OnInit {
  private readonly api = inject(CustomersApi);
  private readonly router = inject(Router);

  /** Route parameter: set when editing, absent when creating. */
  readonly id = input<string>();

  protected readonly loading = signal(false);
  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saveError = signal<string | null>(null);
  protected readonly outdated = signal(false);
  private version = 0;

  protected readonly form = inject(NonNullableFormBuilder).group({
    kind: ['Company' as CustomerKind, Validators.required],
    name: ['', [Validators.required, Validators.maxLength(200)]],
    email: ['', [Validators.email, Validators.maxLength(256)]],
    phone: ['', Validators.maxLength(50)],
    vatId: ['', Validators.maxLength(20)],
    language: ['de'],
    street: ['', Validators.maxLength(200)],
    postalCode: ['', Validators.maxLength(20)],
    city: ['', Validators.maxLength(100)],
    country: ['', Validators.pattern(/^[A-Za-z]{2}$/)],
  });

  ngOnInit(): void {
    if (this.id()) {
      void this.reload();
    }
  }

  protected showError(control: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[control];
    return c.invalid && (c.touched || c.dirty);
  }

  protected async reload(): Promise<void> {
    const id = this.id();
    if (!id) return;
    this.loading.set(true);
    try {
      this.fill(await this.api.get(id));
      this.loaded.set(true);
      this.saveError.set(null);
      this.outdated.set(false);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.saveError.set(null);
    this.outdated.set(false);
    try {
      const id = this.id();
      const saved = id
        ? await this.api.update(id, this.version, this.toRequest())
        : await this.api.create(this.toRequest());
      await this.router.navigate(['/customers', saved.id]);
    } catch (error) {
      // 412: someone else saved in the meantime. Don't overwrite their changes; offer to reload.
      this.outdated.set(error instanceof HttpErrorResponse && error.status === 412);
      this.saveError.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  private fill(customer: CustomerDetail): void {
    this.version = customer.version;
    this.form.reset({
      kind: customer.kind as CustomerKind,
      name: customer.name,
      email: customer.email ?? '',
      phone: customer.phone ?? '',
      vatId: customer.vatId ?? '',
      language: customer.language,
      street: customer.billingAddress.street ?? '',
      postalCode: customer.billingAddress.postalCode ?? '',
      city: customer.billingAddress.city ?? '',
      country: customer.billingAddress.country ?? '',
    });
  }

  private toRequest(): CustomerRequest {
    const v = this.form.getRawValue();
    return {
      kind: v.kind,
      name: v.name.trim(),
      email: orNull(v.email),
      phone: orNull(v.phone),
      vatId: v.kind === 'Company' ? orNull(v.vatId) : null,
      language: v.language,
      billingAddress: {
        street: orNull(v.street),
        postalCode: orNull(v.postalCode),
        city: orNull(v.city),
        country: orNull(v.country)?.toUpperCase() ?? null,
      },
    };
  }
}
