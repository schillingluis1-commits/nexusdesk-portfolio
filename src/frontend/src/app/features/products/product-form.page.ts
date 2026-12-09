import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ProductDetail, ProductRequest } from '../../core/api/api.types';
import { AuthService } from '../../core/auth/auth.service';
import { problemCode, problemMessage } from '../../core/http/problem';
import { HistoryComponent } from '../audit/history.component';
import { ProductsApi } from './products.api';
import { UNITS } from '../../shared/units';

/** Same limits as the backend (numeric(19,4) prices, numeric(5,2) tax rates). */
const PRICE_DECIMALS = 4;
const PRICE_MAX = 1_000_000_000;
const SKU_PATTERN = /^\s*[A-Za-z0-9._/-]{1,40}\s*$/;

/** At most `decimals` decimal places, e.g. 19.99 for 2. Empty values are left to Validators.required. */
function maxDecimals(decimals: number): ValidatorFn {
  const factor = 10 ** decimals;
  return (control: AbstractControl<number | null>): ValidationErrors | null => {
    const value = control.value;
    return value === null || Math.round(value * factor) / factor === value ? null : { decimals: { max: decimals } };
  };
}

/** Create (/products/new) and edit (/products/:id) a product; archive and reactivate it. */
@Component({
  selector: 'app-product-form-page',
  imports: [ReactiveFormsModule, RouterLink, HistoryComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="back" routerLink="/products">← Products</a>

    <header class="page-header">
      <div>
        @if (product(); as p) {
          <p class="muted sku">{{ p.sku }}</p>
        }
        <h1>{{ id() ? (product()?.name ?? 'Product') : 'New product' }}</h1>
      </div>
      @if (archived()) {
        <span class="badge badge-muted">Archived</span>
      }
      <span class="spacer"></span>
      @if (product(); as p) {
        @if (archived()) {
          <button class="btn btn-secondary" type="button" [disabled]="saving()" (click)="setArchived(p, false)">Reactivate</button>
        } @else {
          <button class="btn btn-secondary" type="button" [disabled]="saving()" (click)="setArchived(p, true)">Archive</button>
        }
      }
    </header>

    @if (loadError()) {
      <p class="alert" role="alert">{{ loadError() }}</p>
    } @else if (id() && !product()) {
      <!-- Not editable before the data is there: a late load would overwrite what the user typed. -->
      <p class="muted">Loading product…</p>
    } @else {
      @if (archived()) {
        <p class="notice">This product is archived and read-only. Reactivate it to make changes.</p>
      }

      <form class="card form" [formGroup]="form" (ngSubmit)="save()" novalidate>
        @if (saveError()) {
          <div class="alert" role="alert">
            {{ saveError() }}
            @if (outdated()) {
              <button type="button" class="btn btn-secondary" (click)="reload()">Load latest version</button>
            }
          </div>
        }

        <div class="grid-sku">
          <div class="field">
            <label for="sku">SKU</label>
            <input id="sku" formControlName="sku" required aria-describedby="sku-hint" [attr.aria-invalid]="showError('sku')"
                   (input)="skuTaken.set(false)" />
            @if (skuTaken()) {
              <span class="field-error">Another product already has this SKU.</span>
            } @else if (showError('sku')) {
              <span class="field-error">Enter up to 40 letters, digits or - _ . /</span>
            } @else {
              <span id="sku-hint" class="field-hint">Your article number, unique per organization</span>
            }
          </div>
          <div class="field">
            <label for="name">Name</label>
            <input id="name" formControlName="name" required [attr.aria-invalid]="showError('name')" />
            @if (showError('name')) {
              <span class="field-error">Enter a name (at most 200 characters).</span>
            }
          </div>
        </div>

        <div class="field">
          <label for="description">Description</label>
          <textarea id="description" formControlName="description" rows="3"
                    [attr.aria-invalid]="showError('description')"></textarea>
          @if (showError('description')) {
            <span class="field-error">At most 2000 characters.</span>
          }
        </div>

        <div class="grid-price">
          <div class="field">
            <label for="unitPrice">Net price</label>
            <input id="unitPrice" type="number" inputmode="decimal" min="0" step="0.01" formControlName="unitPrice" required
                   aria-describedby="price-hint" [attr.aria-invalid]="showError('unitPrice')" />
            @if (showError('unitPrice')) {
              <span class="field-error">Enter a price from 0 with at most 4 decimal places.</span>
            } @else {
              <span id="price-hint" class="field-hint">Per unit, without tax</span>
            }
          </div>
          <div class="field">
            <label for="currency">Currency</label>
            <input id="currency" formControlName="currency" maxlength="3" required [attr.aria-invalid]="showError('currency')" />
          </div>
          <div class="field">
            <label for="unit">Unit</label>
            <select id="unit" formControlName="unit">
              @for (unit of units; track unit.code) {
                <option [value]="unit.code">{{ unit.label }}</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="taxRate">Tax rate (%)</label>
            <input id="taxRate" type="number" inputmode="decimal" min="0" max="100" step="0.01" list="tax-rates"
                   formControlName="taxRate" required [attr.aria-invalid]="showError('taxRate')" />
            <datalist id="tax-rates"><option value="19"></option><option value="7"></option><option value="0"></option></datalist>
            @if (showError('taxRate')) {
              <span class="field-error">Enter 0–100 with at most 2 decimal places.</span>
            }
          </div>
        </div>

        @if (!archived()) {
          <div class="actions">
            <button class="btn btn-primary" type="submit" [disabled]="saving()">
              {{ saving() ? 'Saving…' : id() ? 'Save changes' : 'Create product' }}
            </button>
            <a class="btn btn-secondary" routerLink="/products">Cancel</a>
          </div>
        }
      </form>

      @if (product(); as p) {
        @if (auth.canManageOrganization()) {
          <app-history entityType="Product" [entityId]="p.id" />
        }
      }
    }
  `,
  styles: `
    .back {
      display: inline-block;
      margin-bottom: var(--space-4);
      text-decoration: none;
    }
    .sku {
      margin: 0 0 var(--space-1);
      font-size: 0.875rem;
    }
    .spacer {
      flex: 1;
    }
    .form {
      max-width: 48rem;
    }
    .notice {
      max-width: 48rem;
      margin-top: 0;
    }
    .grid-sku {
      display: grid;
      grid-template-columns: 1fr 2fr;
      gap: var(--space-4);
    }
    .grid-price {
      display: grid;
      grid-template-columns: 2fr 1fr 2fr 1.5fr;
      gap: var(--space-4);
    }
    @media (max-width: 40rem) {
      .grid-sku,
      .grid-price {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class ProductFormPage implements OnInit {
  private readonly api = inject(ProductsApi);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  /** Route parameter: set when editing, absent when creating. */
  readonly id = input<string>();

  protected readonly units = UNITS;
  protected readonly product = signal<ProductDetail | null>(null);
  protected readonly archived = computed(() => this.product()?.status === 'Archived');
  protected readonly saving = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saveError = signal<string | null>(null);
  protected readonly outdated = signal(false);
  protected readonly skuTaken = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    sku: ['', [Validators.required, Validators.pattern(SKU_PATTERN)]],
    name: ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', Validators.maxLength(2000)],
    unit: ['H87'],
    unitPrice: [
      null as number | null,
      [Validators.required, Validators.min(0), Validators.max(PRICE_MAX), maxDecimals(PRICE_DECIMALS)],
    ],
    // New products start in the organization's currency.
    currency: [this.auth.me()?.tenant.defaultCurrency ?? 'EUR', [Validators.required, Validators.pattern(/^\s*[A-Za-z]{3}\s*$/)]],
    taxRate: [null as number | null, [Validators.required, Validators.min(0), Validators.max(100), maxDecimals(2)]],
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
    try {
      this.show(await this.api.get(id));
      this.saveError.set(null);
      this.outdated.set(false);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const product = this.product();
    await this.run(async () => {
      if (product) {
        await this.api.update(product.id, product.version, this.toRequest());
      } else {
        await this.api.create(this.toRequest());
      }
      await this.router.navigate(['/products']);
    });
  }

  protected async setArchived(product: ProductDetail, archive: boolean): Promise<void> {
    await this.run(async () => {
      this.show(await (archive ? this.api.archive(product) : this.api.reactivate(product)));
    });
  }

  /** Runs a change and turns failures into messages; a 412 (someone else saved first) offers to reload. */
  private async run(change: () => Promise<void>): Promise<void> {
    this.saving.set(true);
    this.saveError.set(null);
    this.outdated.set(false);
    try {
      await change();
    } catch (error) {
      if (problemCode(error) === 'Catalog.Product.Sku.Taken') {
        this.skuTaken.set(true);
      } else {
        this.outdated.set(error instanceof HttpErrorResponse && error.status === 412);
        this.saveError.set(problemMessage(error));
      }
    } finally {
      this.saving.set(false);
    }
  }

  private show(product: ProductDetail): void {
    this.product.set(product);
    this.form.reset({
      sku: product.sku,
      name: product.name,
      description: product.description ?? '',
      unit: product.unit,
      unitPrice: product.unitPrice,
      currency: product.currency,
      taxRate: product.taxRate,
    });
    if (product.status === 'Archived') {
      this.form.disable();
    } else {
      this.form.enable();
    }
  }

  private toRequest(): ProductRequest {
    const v = this.form.getRawValue();
    const description = v.description.trim();
    return {
      sku: v.sku.trim().toUpperCase(),
      name: v.name.trim(),
      description: description === '' ? null : description,
      unit: v.unit,
      unitPrice: v.unitPrice,
      currency: v.currency.trim().toUpperCase(),
      taxRate: v.taxRate,
    };
  }
}
