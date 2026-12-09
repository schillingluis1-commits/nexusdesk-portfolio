import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, from, switchMap } from 'rxjs';
import {
  DocumentLanguage,
  Invoice,
  InvoiceLine,
  InvoiceLineRequest,
  PaymentMethod,
  ProductSummary,
  VatTreatment,
} from '../../core/api/api.types';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem';
import { unitLabel } from '../../shared/units';
import { HistoryComponent } from '../audit/history.component';
import { ProductsApi } from '../products/products.api';
import { statusLabel, todayIso, VAT_TREATMENTS, vatTreatmentLabel } from './invoice-format';
import { InvoicesApi } from './invoices.api';
import { LineFormComponent } from './line-form.component';

/** Which line editor is open: none, the product picker, a new free line, or the id of the line being edited. */
type LineEditor = null | 'product' | 'free' | string;

/**
 * One invoice. A draft is edited here (details, lines, totals) and issued; an issued invoice is shown as
 * its stored PDF (ZUGFeRD) with payments and downloads, and can be cancelled while unpaid.
 */
@Component({
  selector: 'app-invoice-page',
  imports: [RouterLink, ReactiveFormsModule, CurrencyPipe, DatePipe, DecimalPipe, LineFormComponent, HistoryComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="back" routerLink="/invoices">← Invoices</a>

    @if (loadError()) {
      <p class="alert" role="alert">{{ loadError() }}</p>
    } @else if (invoice(); as inv) {
      <header class="page-header">
        <h1>{{ title() }}</h1>
        <span class="badge" [class.badge-muted]="inv.status === 'Draft' || inv.status === 'Cancelled'">{{ status() }}</span>
        <span class="spacer"></span>
        @if (isDraft()) {
          <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="deleteDraft(inv)">Delete draft</button>
          <a class="btn btn-secondary" [href]="api.pdfUrl(inv.id)" target="_blank" rel="noopener">Preview PDF</a>
          <button class="btn btn-primary" type="button" [disabled]="busy() || details.dirty" (click)="issue(inv)">Issue invoice</button>
        } @else {
          <a class="btn btn-secondary" [href]="api.pdfUrl(inv.id, true)" download>Download PDF</a>
          <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="downloadXRechnung(inv)">Download XRechnung</button>
          @if (cancellable()) {
            <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="cancel(inv)">Cancel invoice</button>
          }
        }
      </header>

      @if (error()) {
        <div class="alert" role="alert">
          {{ error() }}
          @if (outdated()) {
            <button type="button" class="btn btn-secondary" (click)="reload()">Load latest version</button>
          }
        </div>
      }

      @if (isDraft()) {
        @if (details.dirty) {
          <p class="notice">Save the details before issuing.</p>
        }

        <section class="card" aria-labelledby="details-title">
          <h2 id="details-title">Details</h2>
          <div class="draft-head">
            <address class="recipient">
              <strong>{{ inv.recipient.name }}</strong> <span class="muted customer-number">{{ inv.recipient.customerNumber }}</span><br />
              @if (inv.recipient.street) { {{ inv.recipient.street }}<br /> }
              {{ inv.recipient.postalCode }} {{ inv.recipient.city }} {{ inv.recipient.country }}
              <div><a [routerLink]="['/customers', inv.customerId]">Customer details</a></div>
            </address>
            <form class="form" [formGroup]="details" (ngSubmit)="saveDetails(inv)" novalidate>
              <div class="details-grid">
                <div class="field">
                  <label for="serviceDate">Service date</label>
                  <input id="serviceDate" type="date" formControlName="serviceDate" />
                </div>
                <div class="field">
                  <label for="serviceEndDate">Service until (optional)</label>
                  <input id="serviceEndDate" type="date" formControlName="serviceEndDate" />
                </div>
                <div class="field">
                  <label for="paymentTermDays">Payment term (days)</label>
                  <input id="paymentTermDays" type="number" min="0" max="365" step="1" formControlName="paymentTermDays" />
                </div>
              </div>
              <div class="details-grid">
                <div class="field">
                  <label for="vatTreatment">VAT</label>
                  @if (inv.vatTreatment === 'SmallBusiness') {
                    <input id="vatTreatment" [value]="vatTreatmentLabel('SmallBusiness')" readonly />
                  } @else {
                    <select id="vatTreatment" formControlName="vatTreatment">
                      @for (treatment of vatTreatments; track treatment.value) {
                        <option [value]="treatment.value">{{ treatment.label }}</option>
                      }
                    </select>
                  }
                </div>
                <div class="field">
                  <label for="language">Invoice language</label>
                  <select id="language" formControlName="language">
                    <option value="de">German</option>
                    <option value="en">English</option>
                  </select>
                </div>
                <div class="field">
                  <label for="buyerReference">Customer reference (optional)</label>
                  <input id="buyerReference" formControlName="buyerReference" maxlength="100" placeholder="Order no. or Leitweg-ID" />
                </div>
              </div>
              <div class="field">
                <label for="notes">Notes on the invoice</label>
                <textarea id="notes" formControlName="notes" rows="2"></textarea>
              </div>
              <div class="actions">
                <button class="btn btn-secondary" type="submit" [disabled]="busy() || !details.dirty">Save details</button>
              </div>
            </form>
          </div>
        </section>

        <section class="card" aria-labelledby="lines-title">
          <div class="section-header">
            <h2 id="lines-title">Lines</h2>
            @if (editor() === null) {
              <div class="actions">
                <button class="btn btn-secondary" type="button" (click)="editor.set('product')">Add product</button>
                <button class="btn btn-secondary" type="button" (click)="editor.set('free')">Add free line</button>
              </div>
            }
          </div>

          @if (editor() === 'product') {
            <div class="picker">
              <div class="field">
                <label for="product-search">Product</label>
                <input id="product-search" type="search" placeholder="Search products by name or SKU…"
                       [value]="productSearch()" (input)="productSearch.set($any($event.target).value)" />
              </div>
              <ul class="choices">
                @for (product of products(); track product.id) {
                  <li>
                    <button type="button" class="choice" [disabled]="busy()" (click)="addProduct(inv, product)">
                      <span><strong>{{ product.name }}</strong> <span class="muted">{{ product.sku }}</span></span>
                      <span>{{ product.unitPrice | currency: product.currency : 'symbol' : '1.2-4' }} / {{ unitLabel(product.unit) }}</span>
                    </button>
                  </li>
                } @empty {
                  <li class="muted">No active products found.</li>
                }
              </ul>
              <div><button class="btn btn-link" type="button" (click)="editor.set(null)">Close</button></div>
            </div>
          } @else if (editor() === 'free') {
            <app-line-form [busy]="busy()" (saved)="addLine(inv, $event)" (cancelled)="editor.set(null)" />
          }

          @if (inv.lines.length === 0) {
            <p class="muted">No lines yet. Add a product or a free line.</p>
          } @else {
            <table class="table">
              <thead>
                <tr>
                  <th scope="col">Pos.</th>
                  <th scope="col">Description</th>
                  <th scope="col" class="num">Quantity</th>
                  <th scope="col" class="num">Unit price</th>
                  <th scope="col" class="num">Tax</th>
                  <th scope="col" class="num">Net</th>
                  <th scope="col"><span class="visually-hidden">Actions</span></th>
                </tr>
              </thead>
              <tbody>
                @for (line of inv.lines; track line.id) {
                  @if (editor() === line.id) {
                    <tr>
                      <td colspan="7">
                        <app-line-form [line]="line" [busy]="busy()" (saved)="updateLine(inv, line, $event)" (cancelled)="editor.set(null)" />
                      </td>
                    </tr>
                  } @else {
                    <tr>
                      <td>{{ line.position }}</td>
                      <td class="description">{{ line.description }}</td>
                      <td class="num nowrap">{{ line.quantity | number: '1.0-4' }} {{ unitLabel(line.unit) }}</td>
                      <td class="num nowrap">{{ line.unitPrice | currency: inv.currency : 'symbol' : '1.2-4' }}</td>
                      <td class="num">{{ chargedRate(inv, line) | number: '1.0-2' }} %</td>
                      <td class="num nowrap">{{ line.netAmount | currency: inv.currency }}</td>
                      <td class="nowrap">
                        @if (editor() === null) {
                          <button class="btn btn-link" type="button" (click)="editor.set(line.id)">Edit</button>
                          <button class="btn btn-link danger" type="button" [disabled]="busy()" (click)="removeLine(inv, line)">Remove</button>
                        }
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>

            <table class="totals" aria-label="Totals">
              <tbody>
                <tr><th scope="row">Net total</th><td class="num">{{ inv.totalNet | currency: inv.currency }}</td></tr>
                @if (inv.vatTreatment === 'Standard') {
                  @for (tax of inv.taxes; track tax.rate) {
                    <tr><th scope="row">VAT {{ tax.rate | number: '1.0-2' }} %</th><td class="num">{{ tax.tax | currency: inv.currency }}</td></tr>
                  }
                } @else {
                  <tr><th scope="row">{{ vatTreatmentLabel(inv.vatTreatment) }}</th><td class="num">{{ 0 | currency: inv.currency }}</td></tr>
                }
                <tr class="grand"><th scope="row">Total</th><td class="num">{{ inv.totalGross | currency: inv.currency }}</td></tr>
              </tbody>
            </table>
          }
        </section>
      } @else {
        @if (inv.cancelledBy; as by) {
          <p class="notice">
            Cancelled by cancellation invoice <a [routerLink]="['/invoices', by.id]">{{ by.number }}</a>.
          </p>
        }
        @if (inv.cancelsInvoice; as cancels) {
          <p class="notice">Reverses invoice <a [routerLink]="['/invoices', cancels.id]">{{ cancels.number }}</a>.</p>
        }

        <!-- The issued invoice exactly as stored and sent: the ZUGFeRD PDF itself. -->
        <iframe class="pdf card" [src]="pdfFrameUrl()" [title]="title() + ' (PDF)'"></iframe>

        @if (inv.kind === 'Invoice' && inv.status !== 'Cancelled') {
          <section class="card payments" aria-labelledby="payments-title">
            <h2 id="payments-title">Payments</h2>
            @if (inv.payments.length === 0) {
              <p class="muted">No payments yet.</p>
            } @else {
              <table class="table">
                <thead><tr><th scope="col">Date</th><th scope="col">Method</th><th scope="col">Reference</th><th scope="col" class="num">Amount</th></tr></thead>
                <tbody>
                  @for (payment of inv.payments; track payment.id) {
                    <tr>
                      <td>{{ payment.paidOn | date: 'mediumDate' }}</td>
                      <td>{{ methodLabel(payment.method) }}</td>
                      <td>{{ payment.reference ?? '—' }}</td>
                      <td class="num">{{ payment.amount | currency: inv.currency }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            }
            <p><strong>Still due: {{ inv.amountDue | currency: inv.currency }}</strong></p>

            @if (inv.amountDue > 0) {
              <form class="payment-form" [formGroup]="payment" (ngSubmit)="recordPayment(inv)" novalidate>
                <div class="field">
                  <label for="payment-amount">Amount</label>
                  <input id="payment-amount" type="number" inputmode="decimal" min="0.01" step="0.01" formControlName="amount" />
                </div>
                <div class="field">
                  <label for="payment-date">Paid on</label>
                  <input id="payment-date" type="date" formControlName="paidOn" />
                </div>
                <div class="field">
                  <label for="payment-method">Method</label>
                  <select id="payment-method" formControlName="method">
                    @for (method of methods; track method.value) {
                      <option [value]="method.value">{{ method.label }}</option>
                    }
                  </select>
                </div>
                <div class="field">
                  <label for="payment-reference">Reference</label>
                  <input id="payment-reference" formControlName="reference" />
                </div>
                <button class="btn btn-primary" type="submit" [disabled]="busy() || payment.invalid">Record payment</button>
              </form>
            }
          </section>
        }
      }

      @if (auth.canManageOrganization()) {
        <app-history entityType="Invoice" [entityId]="inv.id" />
      }
    } @else {
      <p class="muted">Loading invoice…</p>
    }
  `,
  styles: `
    .back {
      display: inline-block;
      margin-bottom: var(--space-4);
      text-decoration: none;
    }
    .spacer {
      flex: 1;
    }
    section.card {
      margin-bottom: var(--space-6);
    }
    h2 {
      font-size: 1.125rem;
      margin: 0 0 var(--space-4);
    }
    .section-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: var(--space-4);
    }
    .section-header h2 {
      margin: 0;
    }
    .draft-head {
      display: grid;
      grid-template-columns: 1fr 2fr;
      gap: var(--space-6);
    }
    .recipient {
      font-style: normal;
    }
    .customer-number {
      margin-left: var(--space-2);
    }
    /* Three equal columns that may shrink: date and select fields have a wide built-in minimum width. */
    .details-grid {
      display: grid;
      gap: var(--space-4);
      grid-template-columns: repeat(auto-fit, minmax(10rem, 1fr));
    }
    .details-grid .field > * {
      min-width: 0;
    }
    @media (max-width: 48rem) {
      .draft-head {
        grid-template-columns: 1fr;
      }
    }
    .num {
      text-align: right;
      font-variant-numeric: tabular-nums;
    }
    .description {
      white-space: pre-line;
    }
    .totals {
      margin: var(--space-4) 0 0 auto;
      border-collapse: collapse;
      min-width: 18rem;
    }
    .totals th {
      text-align: left;
      font-weight: 400;
      padding: var(--space-1) var(--space-4) var(--space-1) 0;
    }
    .totals .grand th,
    .totals .grand td {
      font-weight: 700;
      border-top: 2px solid var(--color-text);
    }
    .picker {
      display: grid;
      gap: var(--space-3);
      padding: var(--space-4);
      margin: var(--space-4) 0;
      border: 1px solid var(--color-border);
      border-radius: var(--radius);
      background: var(--color-bg);
    }
    .choices {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      gap: var(--space-1);
    }
    .choice {
      width: 100%;
      display: flex;
      justify-content: space-between;
      gap: var(--space-4);
      padding: var(--space-2) var(--space-3);
      border: 1px solid var(--color-border);
      border-radius: var(--radius);
      background: var(--color-surface);
      font: inherit;
      text-align: left;
      cursor: pointer;
    }
    .choice:hover:not(:disabled) {
      border-color: var(--color-primary);
    }
    .payments {
      margin-top: var(--space-6);
    }
    .pdf {
      display: block;
      width: 100%;
      height: min(80vh, 70rem);
      padding: 0;
      border: 1px solid var(--color-border);
    }
    .payment-form {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      gap: var(--space-3);
    }
    .danger {
      color: var(--color-danger);
    }
  `,
})
export class InvoicePage {
  private readonly productsApi = inject(ProductsApi);
  private readonly router = inject(Router);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly sanitizer = inject(DomSanitizer);
  protected readonly api = inject(InvoicesApi);
  protected readonly auth = inject(AuthService);

  /** Route parameter. */
  readonly id = input.required<string>();

  protected readonly unitLabel = unitLabel;
  protected readonly vatTreatments = VAT_TREATMENTS;
  protected readonly vatTreatmentLabel = vatTreatmentLabel;
  protected readonly methods: { value: PaymentMethod; label: string }[] = [
    { value: 'BankTransfer', label: 'Bank transfer' },
    { value: 'Cash', label: 'Cash' },
    { value: 'Card', label: 'Card' },
    { value: 'Other', label: 'Other' },
  ];

  protected readonly invoice = signal<Invoice | null>(null);
  protected readonly busy = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly outdated = signal(false);
  protected readonly editor = signal<LineEditor>(null);
  protected readonly productSearch = signal('');
  protected readonly products = signal<ProductSummary[]>([]);

  protected readonly isDraft = computed(() => this.invoice()?.status === 'Draft');
  protected readonly cancellable = computed(() => {
    const inv = this.invoice();
    return inv?.kind === 'Invoice' && inv.status === 'Issued' && inv.payments.length === 0;
  });
  protected readonly status = computed(() => {
    const inv = this.invoice();
    return inv ? statusLabel(inv) : '';
  });
  /** The PDF endpoint is our own API (same origin), so it may be shown in a frame. */
  protected readonly pdfFrameUrl = computed<SafeResourceUrl>(() =>
    this.sanitizer.bypassSecurityTrustResourceUrl(this.api.pdfUrl(this.id())),
  );
  protected readonly title = computed(() => {
    const inv = this.invoice();
    if (!inv) return '';
    if (inv.status === 'Draft') return 'Draft invoice';
    return `${inv.kind === 'Cancellation' ? 'Cancellation' : 'Invoice'} ${inv.number}`;
  });

  protected readonly details = this.fb.group({
    serviceDate: [''],
    serviceEndDate: [''],
    paymentTermDays: [14 as number | null, [Validators.required, Validators.min(0), Validators.max(365)]],
    notes: [''],
    vatTreatment: ['Standard' as VatTreatment],
    language: ['de' as DocumentLanguage],
    buyerReference: ['', Validators.maxLength(100)],
  });

  protected readonly payment = this.fb.group({
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    paidOn: [todayIso(), Validators.required],
    method: ['BankTransfer' as PaymentMethod],
    reference: [''],
  });

  constructor() {
    const destroyRef = inject(DestroyRef);

    // Links between an invoice and its cancellation stay on this route, so Angular reuses the page:
    // load whenever the id changes, not only once.
    toObservable(this.id)
      .pipe(takeUntilDestroyed(destroyRef))
      .subscribe(() => {
        this.invoice.set(null);
        this.editor.set(null);
        this.loadError.set(null);
        void this.reload();
      });

    // Product search for the "Add product" picker; switchMap drops answers to outdated searches.
    toObservable(this.productSearch)
      .pipe(
        debounceTime(200),
        distinctUntilChanged(),
        switchMap((search) =>
          from(this.productsApi.list({ search, status: 'active', limit: 10 }).then((page) => page.items, () => [])),
        ),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe((products) => this.products.set(products));
  }

  protected async reload(): Promise<void> {
    try {
      this.show(await this.api.get(this.id()));
      this.error.set(null);
      this.outdated.set(false);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected async saveDetails(inv: Invoice): Promise<void> {
    const v = this.details.getRawValue();
    await this.run(() =>
      this.api.updateDraft(inv, {
        customerId: inv.customerId,
        serviceDate: v.serviceDate || null,
        serviceEndDate: v.serviceEndDate || null,
        paymentTermDays: v.paymentTermDays,
        notes: v.notes.trim() || null,
        vatTreatment: v.vatTreatment,
        language: v.language,
        buyerReference: v.buyerReference.trim() || null,
      }),
      { resetDetails: true },
    );
  }

  protected addProduct(inv: Invoice, product: ProductSummary): Promise<void> {
    return this.run(() =>
      this.api.addLine(inv, { productId: product.id, description: null, quantity: 1, unit: null, unitPrice: null, taxRate: null }),
    );
  }

  protected addLine(inv: Invoice, request: InvoiceLineRequest): Promise<void> {
    return this.run(() => this.api.addLine(inv, request));
  }

  protected updateLine(inv: Invoice, line: InvoiceLine, request: InvoiceLineRequest): Promise<void> {
    return this.run(() => this.api.updateLine(inv, line.id, request));
  }

  protected removeLine(inv: Invoice, line: InvoiceLine): Promise<void> {
    return this.run(() => this.api.removeLine(inv, line.id));
  }

  protected async issue(inv: Invoice): Promise<void> {
    const confirmed = confirm(
      'Issue this invoice? It gets the next invoice number and can no longer be changed or deleted, only cancelled.',
    );
    if (confirmed) {
      await this.run(() => this.api.issue(inv));
    }
  }

  protected async deleteDraft(inv: Invoice): Promise<void> {
    if (!confirm('Delete this draft?')) return;
    this.busy.set(true);
    try {
      await this.api.deleteDraft(inv);
      await this.router.navigate(['/invoices']);
    } catch (error) {
      this.fail(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async cancel(inv: Invoice): Promise<void> {
    const confirmed = confirm(
      'Cancel this invoice? A cancellation invoice with the next number is issued that reverses it. This can’t be undone.',
    );
    if (confirmed) {
      await this.run(() => this.api.cancel(inv));
    }
  }

  protected async recordPayment(inv: Invoice): Promise<void> {
    const v = this.payment.getRawValue();
    await this.run(() =>
      this.api.recordPayment(inv, { amount: v.amount, paidOn: v.paidOn, method: v.method, reference: v.reference.trim() || null }),
    );
  }

  protected methodLabel(method: string): string {
    return this.methods.find((m) => m.value === method)?.label ?? method;
  }

  /** The rate actually charged: other treatments than German VAT charge none. */
  protected chargedRate(inv: Invoice, line: InvoiceLine): number {
    return inv.vatTreatment === 'Standard' ? line.taxRate : 0;
  }

  protected async downloadXRechnung(inv: Invoice): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const { blob, fileName } = await this.api.xrechnung(inv);
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch (error) {
      this.fail(error);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Runs a change; on success shows the returned invoice, on a 412 offers to load the latest version.
   * Unsaved edits in the details form survive other changes (adding a line, issuing fails, …) unless
   * the change saved the details themselves.
   */
  private async run(change: () => Promise<Invoice>, { resetDetails = false } = {}): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.outdated.set(false);
    try {
      this.show(await change(), !resetDetails && this.details.dirty);
      this.editor.set(null);
    } catch (error) {
      this.fail(error);
    } finally {
      this.busy.set(false);
    }
  }

  private fail(error: unknown): void {
    this.outdated.set(error instanceof HttpErrorResponse && error.status === 412);
    this.error.set(problemMessage(error));
  }

  private show(inv: Invoice, keepDetailEdits = false): void {
    this.invoice.set(inv);
    this.payment.reset({ amount: inv.amountDue || null, paidOn: todayIso(), method: 'BankTransfer', reference: '' });
    if (keepDetailEdits) return;
    this.details.reset({
      serviceDate: inv.serviceDate ?? '',
      serviceEndDate: inv.serviceEndDate ?? '',
      paymentTermDays: inv.paymentTermDays,
      notes: inv.notes ?? '',
      vatTreatment: inv.vatTreatment as VatTreatment,
      language: inv.language as DocumentLanguage,
      buyerReference: inv.buyerReference ?? '',
    });
  }
}
