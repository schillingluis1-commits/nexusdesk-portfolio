import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { combineLatest, debounceTime, distinctUntilChanged, from, switchMap } from 'rxjs';
import { ProductPage, ProductSummary, StatusFilter } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { ProductsApi } from './products.api';
import { unitLabel } from '../../shared/units';

const PAGE_SIZE = 25;

/** Product list: search as you type, filter by status, load further pages on demand (same pattern as customers). */
@Component({
  selector: 'app-product-list-page',
  imports: [RouterLink, CurrencyPipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <h1>Products</h1>
      <a class="btn btn-primary" routerLink="/products/new">New product</a>
    </header>

    <div class="toolbar">
      <div class="field search">
        <label for="search" class="visually-hidden">Search products</label>
        <input id="search" type="search" placeholder="Search by name or SKU…"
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
      } @else if (loading() && products().length === 0) {
        <p class="muted">Loading products…</p>
      } @else if (products().length === 0) {
        <div class="empty">
          @if (search()) {
            <p>No products match “{{ search() }}”.</p>
          } @else if (status() === 'active') {
            <p>No products yet.</p>
            <a class="btn btn-primary" routerLink="/products/new">Create your first product</a>
          } @else {
            <p>No products here.</p>
          }
        </div>
      } @else {
        <table class="table">
          <thead>
            <tr>
              <th scope="col">SKU</th>
              <th scope="col">Name</th>
              <th scope="col">Unit</th>
              <th scope="col" class="num">Net price</th>
              <th scope="col" class="num">Tax</th>
              @if (status() !== 'active') {
                <th scope="col">Status</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (product of products(); track product.id) {
              <tr>
                <td class="nowrap muted">{{ product.sku }}</td>
                <td><a [routerLink]="['/products', product.id]">{{ product.name }}</a></td>
                <td>{{ unitLabel(product.unit) }}</td>
                <td class="num nowrap">{{ product.unitPrice | currency: product.currency : 'symbol' : '1.2-4' }}</td>
                <td class="num nowrap">{{ product.taxRate | number: '1.0-2' }} %</td>
                @if (status() !== 'active') {
                  <td><span class="badge" [class.badge-muted]="product.status === 'Archived'">{{ product.status }}</span></td>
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
export class ProductListPage {
  private readonly api = inject(ProductsApi);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly unitLabel = unitLabel;
  protected readonly statusOptions: { value: StatusFilter; label: string }[] = [
    { value: 'active', label: 'Active' },
    { value: 'archived', label: 'Archived' },
    { value: 'all', label: 'All' },
  ];

  protected readonly search = signal('');
  protected readonly status = signal<StatusFilter>('active');
  protected readonly products = signal<ProductSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    // First page whenever search (debounced) or status changes; switchMap drops answers to outdated queries.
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

  private show(page: ProductPage, append: boolean): void {
    this.products.update((current) => (append ? [...current, ...page.items] : page.items));
    this.nextCursor.set(page.nextCursor);
  }
}
