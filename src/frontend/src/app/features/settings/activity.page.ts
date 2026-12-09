import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { AuditEntityType, AuditEntry } from '../../core/api/api.types';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem';
import { AuditEntriesComponent } from '../audit/audit-entries.component';
import { AuditApi } from '../audit/audit.api';
import { SettingsTabsComponent } from './settings-tabs.component';

type Filter = AuditEntityType | 'all';

/** The organization's audit log: every change to customers, products, invoices and company details, newest first. */
@Component({
  selector: 'app-activity-page',
  imports: [AuditEntriesComponent, SettingsTabsComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-settings-tabs />
    <header class="page-header">
      <h1>Activity log</h1>
    </header>

    @if (!auth.canManageOrganization()) {
      <p class="notice">Only owners and admins can see the activity log.</p>
    } @else {
      <p class="muted intro">
        Every change to customers, products, invoices and company details: who made it, when, and what changed.
        Entries can't be edited or deleted.
      </p>

      <div class="segmented filter" role="group" aria-label="Show changes to">
        @for (option of filters; track option.value) {
          <button type="button" class="btn btn-secondary" [class.active]="filter() === option.value"
                  [attr.aria-pressed]="filter() === option.value" (click)="select(option.value)">
            {{ option.label }}
          </button>
        }
      </div>

      <section class="card">
        @if (error()) {
          <p class="alert" role="alert">{{ error() }}</p>
        } @else if (entries() === null) {
          <p class="muted">Loading activity…</p>
        } @else if (entries()!.length === 0) {
          <p class="muted">No changes recorded yet.</p>
        } @else {
          <app-audit-entries [entries]="entries()!" [showRecord]="true" />
          @if (nextCursor()) {
            <button class="btn btn-secondary" type="button" [disabled]="loading()" (click)="loadMore()">Show older changes</button>
          }
        }
      </section>
    }
  `,
  styles: `
    .intro {
      max-width: 48rem;
      margin-top: 0;
    }
    .filter {
      margin-bottom: var(--space-4);
    }
  `,
})
export class ActivityPage implements OnInit {
  private readonly api = inject(AuditApi);
  protected readonly auth = inject(AuthService);

  protected readonly filters: { value: Filter; label: string }[] = [
    { value: 'all', label: 'All' },
    { value: 'Customer', label: 'Customers' },
    { value: 'Product', label: 'Products' },
    { value: 'Invoice', label: 'Invoices' },
    { value: 'Company', label: 'Company' },
  ];

  protected readonly filter = signal<Filter>('all');
  protected readonly entries = signal<AuditEntry[] | null>(null);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    if (this.auth.canManageOrganization()) {
      void this.load(null);
    }
  }

  protected select(filter: Filter): void {
    this.filter.set(filter);
    this.entries.set(null);
    void this.load(null);
  }

  protected loadMore(): void {
    void this.load(this.nextCursor());
  }

  private async load(cursor: string | null): Promise<void> {
    const filter = this.filter();
    this.loading.set(true);
    this.error.set(null);
    try {
      const page = await this.api.list({ entityType: filter === 'all' ? undefined : filter, cursor });
      if (filter !== this.filter()) {
        return; // the user picked another filter meanwhile
      }
      this.entries.update((current) => [...(cursor ? (current ?? []) : []), ...page.items]);
      this.nextCursor.set(page.nextCursor);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }
}
