import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuditEntry } from '../../core/api/api.types';
import { describeEntry, displayValue, entityLink, fieldLabel } from './audit-format';

/** A list of audit entries: when, who, what, and the changed fields with old and new value. */
@Component({
  selector: 'app-audit-entries',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ol class="entries">
      @for (entry of entries(); track entry.id) {
        <li>
          <div class="entry-head">
            <strong>{{ describe(entry) }}</strong>
            @if (showRecord() && entry.entityLabel) {
              @if (link(entry); as target) {
                <a [routerLink]="target">{{ entry.entityLabel }}</a>
              } @else {
                <span>{{ entry.entityLabel }}</span>
              }
            }
            <span class="muted">
              <time [attr.datetime]="entry.occurredAt">{{ entry.occurredAt | date: 'medium' }}</time>
              · {{ entry.userName ?? 'unknown user' }}
            </span>
          </div>
          @if (entry.changes.length) {
            <table class="changes">
              <thead class="visually-hidden">
                <tr><th scope="col">Field</th><th scope="col">Before</th><th scope="col">After</th></tr>
              </thead>
              <tbody>
                @for (change of entry.changes; track change.field) {
                  <tr>
                    <th scope="row">{{ label(change.field) }}</th>
                    @if (entry.action === 'Updated') {
                      <td class="old">{{ value(change.old) }}</td>
                      <td aria-hidden="true">→</td>
                    }
                    <td>{{ value(entry.action === 'Deleted' ? change.old : change.new) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </li>
      }
    </ol>
  `,
  styles: `
    .entries {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    .entries > li {
      padding: var(--space-3) 0;
      border-top: 1px solid var(--color-border);
    }
    .entries > li:first-child {
      border-top: none;
    }
    .entry-head {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      align-items: baseline;
    }
    .entry-head .muted {
      font-size: 0.875rem;
    }
    .changes {
      margin-top: var(--space-2);
      border-collapse: collapse;
      font-size: 0.875rem;
    }
    .changes th,
    .changes td {
      padding: 2px var(--space-3) 2px 0;
      text-align: left;
      vertical-align: top;
      overflow-wrap: anywhere;
    }
    .changes th {
      font-weight: 600;
      color: var(--color-text-muted);
      white-space: nowrap;
    }
    .old {
      color: var(--color-text-muted);
      text-decoration: line-through;
    }
  `,
})
export class AuditEntriesComponent {
  readonly entries = input.required<AuditEntry[]>();
  /** Show which record an entry belongs to (organization-wide log); a record's own history doesn't need it. */
  readonly showRecord = input(false);

  protected readonly describe = describeEntry;
  protected readonly label = fieldLabel;
  protected readonly value = displayValue;
  protected readonly link = entityLink;
}
