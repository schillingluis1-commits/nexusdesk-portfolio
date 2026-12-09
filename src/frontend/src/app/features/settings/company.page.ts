import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Company, CompanyRequest } from '../../core/api/api.types';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem';
import { CompanyApi } from './company.api';
import { SettingsTabsComponent } from './settings-tabs.component';

const orNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/** Company details printed on every invoice. Owners and admins edit them; members see them read-only. */
@Component({
  selector: 'app-company-page',
  imports: [ReactiveFormsModule, SettingsTabsComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-settings-tabs />
    <header class="page-header">
      <h1>Company details</h1>
    </header>
    <p class="muted intro">
      These details appear on every invoice you issue. German invoices must show your full address and your
      VAT ID or tax number. Issued invoices keep the details they were issued with.
    </p>

    @if (loadError()) {
      <p class="alert" role="alert">{{ loadError() }}</p>
    } @else if (!company()) {
      <p class="muted">Loading company details…</p>
    } @else {
      @if (!canEdit()) {
        <p class="notice">Only owners and admins can change the company details.</p>
      }
      @if (saved()) {
        <p class="success" role="status">Saved.</p>
      }

      <form class="card form" [formGroup]="form" (ngSubmit)="save()" novalidate>
        @if (saveError()) {
          <div class="alert" role="alert">
            {{ saveError() }}
            @if (outdated()) {
              <button type="button" class="btn btn-secondary" (click)="load()">Load latest version</button>
            }
          </div>
        }

        <div class="field">
          <label for="name">Company name</label>
          <input id="name" formControlName="name" required [attr.aria-invalid]="showError('name')" />
          @if (showError('name')) {
            <span class="field-error">Enter the company name (at most 200 characters).</span>
          }
        </div>

        <fieldset class="field">
          <legend>Address</legend>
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
              <input id="country" formControlName="country" maxlength="2" placeholder="DE" aria-describedby="country-hint"
                     [attr.aria-invalid]="showError('country')" />
              <span id="country-hint" class="field-hint">Two-letter code</span>
            </div>
          </div>
        </fieldset>

        <fieldset class="field">
          <legend>Tax</legend>
          <div class="grid-2">
            <div class="field">
              <label for="vatId">VAT ID</label>
              <input id="vatId" formControlName="vatId" placeholder="DE123456789" />
            </div>
            <div class="field">
              <label for="taxNumber">Tax number</label>
              <input id="taxNumber" formControlName="taxNumber" placeholder="22/815/08151" />
            </div>
          </div>
          <span class="field-hint">At least one of them is required to issue invoices.</span>
          <label class="checkbox">
            <input type="checkbox" formControlName="smallBusiness" />
            Small business (Kleinunternehmer, § 19 UStG): invoices without VAT
          </label>
        </fieldset>

        <fieldset class="field">
          <legend>Contact and bank details (invoice footer)</legend>
          <span class="field-hint">Email, phone and IBAN are also needed to send invoices as XRechnung.</span>
          <div class="grid-2">
            <div class="field">
              <label for="email">Email</label>
              <input id="email" type="email" formControlName="email" [attr.aria-invalid]="showError('email')" />
            </div>
            <div class="field">
              <label for="phone">Phone</label>
              <input id="phone" type="tel" formControlName="phone" />
            </div>
          </div>
          <div class="grid-3">
            <div class="field">
              <label for="iban">IBAN</label>
              <input id="iban" formControlName="iban" />
            </div>
            <div class="field">
              <label for="bic">BIC</label>
              <input id="bic" formControlName="bic" />
            </div>
            <div class="field">
              <label for="bankName">Bank</label>
              <input id="bankName" formControlName="bankName" />
            </div>
          </div>
        </fieldset>

        @if (canEdit()) {
          <div class="actions">
            <button class="btn btn-primary" type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save' }}</button>
          </div>
        }
      </form>
    }
  `,
  styles: `
    .intro {
      max-width: 48rem;
      margin-top: 0;
    }
    .form,
    .notice {
      max-width: 48rem;
    }
    .checkbox {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      margin-top: var(--space-3);
    }
    .success {
      color: var(--color-primary);
      font-weight: 600;
    }
  `,
})
export class CompanyPage implements OnInit {
  private readonly api = inject(CompanyApi);
  private readonly auth = inject(AuthService);

  protected readonly canEdit = this.auth.canManageOrganization;
  protected readonly company = signal<Company | null>(null);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saveError = signal<string | null>(null);
  protected readonly outdated = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    street: ['', Validators.maxLength(200)],
    postalCode: ['', Validators.maxLength(20)],
    city: ['', Validators.maxLength(100)],
    country: ['', Validators.pattern(/^\s*[A-Za-z]{2}\s*$/)],
    vatId: [''],
    taxNumber: [''],
    email: ['', Validators.email],
    phone: [''],
    iban: [''],
    bic: [''],
    bankName: [''],
    smallBusiness: [false],
  });

  ngOnInit(): void {
    void this.load();
  }

  protected showError(control: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[control];
    return c.invalid && (c.touched || c.dirty);
  }

  protected async load(): Promise<void> {
    try {
      this.show(await this.api.get());
      this.saveError.set(null);
      this.outdated.set(false);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected async save(): Promise<void> {
    const company = this.company();
    if (!company) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.saved.set(false);
    this.saveError.set(null);
    this.outdated.set(false);
    try {
      this.show(await this.api.update(company.version, this.toRequest()));
      this.saved.set(true);
    } catch (error) {
      this.outdated.set(error instanceof HttpErrorResponse && error.status === 412);
      this.saveError.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  private show(company: Company): void {
    this.company.set(company);
    this.form.reset({
      name: company.name,
      street: company.street ?? '',
      postalCode: company.postalCode ?? '',
      city: company.city ?? '',
      country: company.country ?? '',
      vatId: company.vatId ?? '',
      taxNumber: company.taxNumber ?? '',
      email: company.email ?? '',
      phone: company.phone ?? '',
      iban: company.iban ?? '',
      bic: company.bic ?? '',
      bankName: company.bankName ?? '',
      smallBusiness: company.smallBusiness,
    });
    if (this.canEdit()) {
      this.form.enable();
    } else {
      this.form.disable();
    }
  }

  private toRequest(): CompanyRequest {
    const v = this.form.getRawValue();
    return {
      name: v.name.trim(),
      street: orNull(v.street),
      postalCode: orNull(v.postalCode),
      city: orNull(v.city),
      country: orNull(v.country)?.toUpperCase() ?? null,
      vatId: orNull(v.vatId),
      taxNumber: orNull(v.taxNumber),
      email: orNull(v.email),
      phone: orNull(v.phone),
      iban: orNull(v.iban),
      bic: orNull(v.bic),
      bankName: orNull(v.bankName),
      smallBusiness: v.smallBusiness,
    };
  }
}
