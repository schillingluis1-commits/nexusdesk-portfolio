import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { combineLatest, debounceTime, distinctUntilChanged, from, switchMap } from 'rxjs';
import { InvoicePage, InvoiceStatusFilter, InvoiceSummary } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { isOverdue, statusLabel } from './invoice-format';
import { InvoicesApi } from './invoices.api';

const PAGE_SIZE = 25;

/** Invoice list, newest first: search by number or customer, filter by status (same pattern as customers). */
@Component({
  selector: 'app-invoice-list-page',
  imports: [RouterLink, CurrencyPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <h1>Invoices</h1>
      <a class="btn btn-primary" routerLink="/invoices/new">New invoice</a>
    </header>

    <div class="toolbar">
      <div class="field search">
        <label for="search" class="visually-hidden">Search invoices</label>
        <input id="search" type="search" placeholder="Search by invoice number or customer…"
               [value]="search()" (input)="search.set($any($event.target).value)" />
      </div>
      <div class="segmented" role="group" aria-label="Status">
        @for (option of statusOptions; track option.value) {
          <button type="button" class="btn btn-secondary" [class.active]="status() === option.value"
                  [attr.aria-pressed]="status() === option.value" (click)="status.set(option.value)">
            {{ option.label }}
          </button>
        }
      </div>
    </div>

    <section class="card table-card">
      @if (error()) {
        <p class="alert" role="alert">{{ error() }}</p>
      } @else if (loading() && invoices().length === 0) {
        <p class="muted">Loading invoices…</p>
      } @else if (invoices().length === 0) {
        <div class="empty">
          @if (search()) {
            <p>No invoices match “{{ search() }}”.</p>
          } @else if (status() === 'all') {
            <p>No invoices yet.</p>
            <a class="btn btn-primary" routerLink="/invoices/new">Write your first invoice</a>
          } @else {
            <p>No invoices here.</p>
          }
        </div>
      } @else {
        <table class="table">
          <thead>
            <tr>
              <th scope="col">Number</th>
              <th scope="col">Customer</th>
              <th scope="col">Date</th>
              <th scope="col">Due</th>
              <th scope="col" class="num">Total</th>
              <th scope="col" class="num">Due amount</th>
              <th scope="col">Status</th>
            </tr>
          </thead>
          <tbody>
            @for (invoice of invoices(); track invoice.id) {
              <tr>
                <td class="nowrap"><a [routerLink]="['/invoices', invoice.id]">{{ invoice.number ?? 'Draft' }}</a></td>
                <td>{{ invoice.customerName }} <span class="muted">{{ invoice.customerNumber }}</span></td>
                <td class="nowrap">{{ invoice.issueDate ? (invoice.issueDate | date: 'mediumDate') : '—' }}</td>
                <td class="nowrap">{{ invoice.dueDate ? (invoice.dueDate | date: 'mediumDate') : '—' }}</td>
                <td class="num nowrap">{{ invoice.totalGross | currency: invoice.currency }}</td>
                <td class="num nowrap">{{ invoice.amountDue ? (invoice.amountDue | currency: invoice.currency) : '—' }}</td>
                <td>
                  <span class="badge" [class.badge-muted]="muted(invoice)" [class.badge-danger]="overdue(invoice)">
                    {{ label(invoice) }}
                  </span>
                </td>
              </tr>
            }
          </tbody>
        </table>
        @if (nextCursor()) {
          <div class="load-more">
            <button type="button" class="btn btn-secondary" [disabled]="loading()" (click)="loadMore()">
              {{ loading() ? 'Loading…' : 'Load more' }}
            </button>
          </div>
        }
      }
    </section>
  `,
  styles: `
    .toolbar {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-4);
      align-items: center;
      margin-bottom: var(--space-4);
    }
    .search {
      flex: 1;
      min-width: 16rem;
    }
    .table-card {
      padding: 0;
      overflow-x: auto;
    }
    .table-card > .alert,
    .table-card > .muted {
      margin: var(--space-6);
    }
    .num {
      text-align: right;
      font-variant-numeric: tabular-nums;
    }
    .empty {
      padding: var(--space-8);
      text-align: center;
      color: var(--color-text-muted);
    }
    .load-more {
      padding: var(--space-4);
      text-align: center;
    }
  `,
})
export class InvoiceListPage {
  private readonly api = inject(InvoicesApi);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusOptions: { value: InvoiceStatusFilter; label: string }[] = [
    { value: 'all', label: 'All' },
    { value: 'draft', label: 'Drafts' },
    { value: 'open', label: 'Open' },
    { value: 'paid', label: 'Paid' },
    { value: 'cancelled', label: 'Cancelled' },
  ];

  protected readonly label = statusLabel;
  protected readonly overdue = (invoice: InvoiceSummary) => isOverdue(invoice);
  protected readonly muted = (invoice: InvoiceSummary) =>
    invoice.status === 'Draft' || invoice.status === 'Cancelled' || invoice.kind === 'Cancellation';

  protected readonly search = signal('');
  protected readonly status = signal<InvoiceStatusFilter>('all');
  protected readonly invoices = signal<InvoiceSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    combineLatest([
      toObservable(this.search).pipe(debounceTime(250), distinctUntilChanged()),
      toObservable(this.status),
    ])
      .pipe(
        switchMap(([search, status]) => {
          this.loading.set(true);
          this.error.set(null);
          return from(
            this.api
              .list({ search, status, limit: PAGE_SIZE })
              .then((page) => ({ page }), (error: unknown) => ({ error })),
          );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((result) => {
        if ('page' in result) {
          this.show(result.page, false);
        } else {
          this.error.set(problemMessage(result.error));
        }
        this.loading.set(false);
      });
  }

  protected async loadMore(): Promise<void> {
    this.loading.set(true);
    try {
      const page = await this.api.list({
        search: this.search(),
        status: this.status(),
        cursor: this.nextCursor(),
        limit: PAGE_SIZE,
      });
      this.show(page, true);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private show(page: InvoicePage, append: boolean): void {
    this.invoices.update((current) => (append ? [...current, ...page.items] : page.items));
    this.nextCursor.set(page.nextCursor);
  }
}
