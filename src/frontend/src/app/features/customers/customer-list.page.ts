import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { combineLatest, debounceTime, distinctUntilChanged, from, switchMap } from 'rxjs';
import { CustomerPage, CustomerStatusFilter, CustomerSummary } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { CustomersApi } from './customers.api';

const PAGE_SIZE = 25;

/** Customer list: search as you type, filter by status, load further pages on demand. */
@Component({
  selector: 'app-customer-list-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <h1>Customers</h1>
      <a class="btn btn-primary" routerLink="/customers/new">New customer</a>
    </header>

    <div class="toolbar">
      <div class="field search">
        <label for="search" class="visually-hidden">Search customers</label>
        <input id="search" type="search" placeholder="Search by name, number, email or city…"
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
      } @else if (loading() && customers().length === 0) {
        <p class="muted">Loading customers…</p>
      } @else if (customers().length === 0) {
        <div class="empty">
          @if (search()) {
            <p>No customers match “{{ search() }}”.</p>
          } @else if (status() === 'active') {
            <p>No customers yet.</p>
            <a class="btn btn-primary" routerLink="/customers/new">Create your first customer</a>
          } @else {
            <p>No customers here.</p>
          }
        </div>
      } @else {
        <table class="table">
          <thead>
            <tr>
              <th scope="col">No.</th>
              <th scope="col">Name</th>
              <th scope="col">Primary contact</th>
              <th scope="col">Email</th>
              <th scope="col">City</th>
              @if (status() !== 'active') {
                <th scope="col">Status</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (customer of customers(); track customer.id) {
              <tr>
                <td class="nowrap muted">{{ customer.number }}</td>
                <td><a [routerLink]="['/customers', customer.id]">{{ customer.name }}</a></td>
                <td>{{ customer.primaryContact ?? '—' }}</td>
                <td>{{ customer.email ?? '—' }}</td>
                <td>{{ customer.city ?? '—' }}</td>
                @if (status() !== 'active') {
                  <td><span class="badge" [class.badge-muted]="customer.status === 'Archived'">{{ customer.status }}</span></td>
                }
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
export class CustomerListPage {
  private readonly api = inject(CustomersApi);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusOptions: { value: CustomerStatusFilter; label: string }[] = [
    { value: 'active', label: 'Active' },
    { value: 'archived', label: 'Archived' },
    { value: 'all', label: 'All' },
  ];

  protected readonly search = signal('');
  protected readonly status = signal<CustomerStatusFilter>('active');
  protected readonly customers = signal<CustomerSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    // First page whenever search (debounced) or status changes. switchMap drops answers to outdated
    // queries, so a slow response for "Mü" can never overwrite the results for "Müller".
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

  private show(page: CustomerPage, append: boolean): void {
    this.customers.update((current) => (append ? [...current, ...page.items] : page.items));
    this.nextCursor.set(page.nextCursor);
  }
}
