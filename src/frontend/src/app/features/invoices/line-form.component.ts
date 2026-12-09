import { ChangeDetectionStrategy, Component, OnInit, input, output } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { inject } from '@angular/core';
import { InvoiceLine, InvoiceLineRequest } from '../../core/api/api.types';
import { UNITS } from '../../shared/units';

/** Add or edit a free invoice line: description, quantity, unit, net unit price, tax rate. */
@Component({
  selector: 'app-line-form',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="line-form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <div class="field">
        <label for="line-description">Description</label>
        <textarea id="line-description" formControlName="description" rows="2" required
                  [attr.aria-invalid]="showError('description')"></textarea>
      </div>
      <div class="line-grid">
        <div class="field">
          <label for="line-quantity">Quantity</label>
          <input id="line-quantity" type="number" inputmode="decimal" min="0" step="any" formControlName="quantity" required
                 [attr.aria-invalid]="showError('quantity')" />
        </div>
        <div class="field">
          <label for="line-unit">Unit</label>
          <select id="line-unit" formControlName="unit">
            @for (unit of units; track unit.code) {
              <option [value]="unit.code">{{ unit.label }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="line-price">Net unit price</label>
          <input id="line-price" type="number" inputmode="decimal" step="0.01" formControlName="unitPrice" required
                 [attr.aria-invalid]="showError('unitPrice')" />
        </div>
        <div class="field">
          <label for="line-tax">Tax rate (%)</label>
          <input id="line-tax" type="number" inputmode="decimal" min="0" max="100" step="0.01" list="line-tax-rates"
                 formControlName="taxRate" required [attr.aria-invalid]="showError('taxRate')" />
          <datalist id="line-tax-rates"><option value="19"></option><option value="7"></option><option value="0"></option></datalist>
        </div>
      </div>
      @if (form.invalid && form.touched) {
        <span class="field-error">Enter a description, a quantity above 0, a price and a tax rate from 0 to 100.</span>
      }
      <div class="actions">
        <button class="btn btn-primary" type="submit" [disabled]="busy()">{{ line() ? 'Save line' : 'Add line' }}</button>
        <button class="btn btn-secondary" type="button" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
  styles: `
    .line-form {
      display: grid;
      gap: var(--space-3);
      padding: var(--space-4);
      border: 1px solid var(--color-border);
      border-radius: var(--radius);
      background: var(--color-bg);
    }
    .line-grid {
      display: grid;
      grid-template-columns: 1fr 1.5fr 1.5fr 1fr;
      gap: var(--space-3);
    }
    @media (max-width: 40rem) {
      .line-grid {
        grid-template-columns: 1fr 1fr;
      }
    }
  `,
})
export class LineFormComponent implements OnInit {
  /** The line to edit; absent for a new line. */
  readonly line = input<InvoiceLine>();
  readonly busy = input(false);
  readonly saved = output<InvoiceLineRequest>();
  readonly cancelled = output<void>();

  protected readonly units = UNITS;
  protected readonly form = inject(NonNullableFormBuilder).group({
    description: ['', [Validators.required, Validators.maxLength(1000)]],
    quantity: [1 as number | null, [Validators.required, Validators.min(0.0001)]],
    unit: ['H87'],
    unitPrice: [null as number | null, Validators.required],
    taxRate: [19 as number | null, [Validators.required, Validators.min(0), Validators.max(100)]],
  });

  ngOnInit(): void {
    const line = this.line();
    if (line) {
      this.form.reset({
        description: line.description,
        quantity: line.quantity,
        unit: line.unit,
        unitPrice: line.unitPrice,
        taxRate: line.taxRate,
      });
    }
  }

  protected showError(control: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[control];
    return c.invalid && (c.touched || c.dirty);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.saved.emit({
      productId: null,
      description: v.description.trim(),
      quantity: v.quantity,
      unit: v.unit,
      unitPrice: v.unitPrice,
      taxRate: v.taxRate,
    });
  }
}
