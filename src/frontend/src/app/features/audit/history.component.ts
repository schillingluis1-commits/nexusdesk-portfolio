import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { AuditEntityType, AuditEntry } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { AuditEntriesComponent } from './audit-entries.component';
import { AuditApi } from './audit.api';

/**
 * "History" of one record (customer, product, invoice), collapsed by default and loaded on first open, so
 * opening a record costs no extra request. Only rendered for owners and admins by the pages that use it.
 */
@Component({
  selector: 'app-history',
  imports: [AuditEntriesComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <details class="card history" (toggle)="toggled($event)">
      <summary><h2>History</h2></summary>
      @if (error()) {
        <p class="alert" role="alert">{{ error() }}</p>
      } @else if (entries() === null) {
        <p class="muted">Loading history…</p>
      } @else if (entries()!.length === 0) {
        <p class="muted">No changes recorded yet.</p>
      } @else {
        <app-audit-entries [entries]="entries()!" />
        @if (nextCursor()) {
          <button class="btn btn-secondary" type="button" [disabled]="loading()" (click)="loadMore()">Show older changes</button>
        }
      }
    </details>
  `,
  styles: `
    .history {
      margin-bottom: var(--space-6);
    }
    summary {
      cursor: pointer;
    }
    summary h2 {
      display: inline;
      font-size: 1.125rem;
    }
    details[open] summary {
      margin-bottom: var(--space-3);
    }
  `,
})
export class HistoryComponent {
  private readonly api = inject(AuditApi);

  readonly entityType = input.required<AuditEntityType>();
  readonly entityId = input.required<string>();

  protected readonly entries = signal<AuditEntry[] | null>(null);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected toggled(event: Event): void {
    if ((event.target as HTMLDetailsElement).open) {
      // Reload on every open: the record may have changed since.
      this.entries.set(null);
      void this.load(null);
    }
  }

  protected loadMore(): void {
    void this.load(this.nextCursor());
  }

  private async load(cursor: string | null): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const page = await this.api.list({ entityType: this.entityType(), entityId: this.entityId(), cursor });
      this.entries.update((current) => [...(cursor ? (current ?? []) : []), ...page.items]);
      this.nextCursor.set(page.nextCursor);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }
}
