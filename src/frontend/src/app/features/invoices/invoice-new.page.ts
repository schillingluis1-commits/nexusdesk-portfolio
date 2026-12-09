import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, from, switchMap } from 'rxjs';
import { CustomerSummary } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { CustomersApi } from '../customers/customers.api';
import { InvoicesApi } from './invoices.api';

/** Step 1 of a new invoice: pick the (active) customer; this creates the draft and opens it. */
@Component({
  selector: 'app-invoice-new-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="back" routerLink="/invoices">← Invoices</a>
    <header class="page-header">
      <h1>New invoice</h1>
    </header>

    <section class="card picker">
      <div class="field">
        <label for="customer-search">Who is the invoice for?</label>
        <input id="customer-search" type="search" placeholder="Search customers by name, number or city…"
               [value]="search()" (input)="search.set($any($event.target).value)" />
      </div>

      @if (error()) {
        <p class="alert" role="alert">{{ error() }}</p>
      }

      <ul class="choices">
        @for (customer of customers(); track customer.id) {
          <li>
            <button type="button" class="choice" [disabled]="creating()" (click)="choose(customer)">
              <strong>{{ customer.name }}</strong>
              <span class="muted">{{ customer.number }}{{ customer.city ? ' · ' + customer.city : '' }}</span>
            </button>
          </li>
        } @empty {
          <li class="muted">
            @if (search()) {
              No active customers match “{{ search() }}”.
            } @else {
              No customers yet. <a routerLink="/customers/new">Create one first.</a>
            }
          </li>
        }
      </ul>
    </section>
  `,
  styles: `
    .back {
      display: inline-block;
      margin-bottom: var(--space-4);
      text-decoration: none;
    }
    .picker {
      max-width: 40rem;
      display: grid;
      gap: var(--space-4);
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
      padding: var(--space-3);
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
  `,
})
export class InvoiceNewPage {
  private readonly customersApi = inject(CustomersApi);
  private readonly invoicesApi = inject(InvoicesApi);
  private readonly router = inject(Router);

  protected readonly search = signal('');
  protected readonly customers = signal<CustomerSummary[]>([]);
  protected readonly creating = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    toObservable(this.search)
      .pipe(
        debounceTime(200),
        distinctUntilChanged(),
        switchMap((search) =>
          from(this.customersApi.list({ search, status: 'active', limit: 10 }).then((page) => page.items, () => [])),
        ),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((customers) => this.customers.set(customers));
  }

  protected async choose(customer: CustomerSummary): Promise<void> {
    this.creating.set(true);
    this.error.set(null);
    try {
      const draft = await this.invoicesApi.createDraft(customer.id);
      await this.router.navigate(['/invoices', draft.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.creating.set(false);
    }
  }
}
