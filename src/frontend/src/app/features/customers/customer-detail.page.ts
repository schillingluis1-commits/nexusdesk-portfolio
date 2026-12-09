import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Contact, ContactRequest, CustomerDetail } from '../../core/api/api.types';
import { problemMessage } from '../../core/http/problem';
import { AuthService } from '../../core/auth/auth.service';
import { HistoryComponent } from '../audit/history.component';
import { ContactFormComponent } from './contact-form.component';
import { CustomersApi } from './customers.api';

/** Which contact form is open: none, "new", or the id of the contact being edited. */
type ContactEditor = null | 'new' | string;

/** One customer: master data, contacts, archive/reactivate. */
@Component({
  selector: 'app-customer-detail-page',
  imports: [RouterLink, DatePipe, ContactFormComponent, HistoryComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="back" routerLink="/customers">← Customers</a>

    @if (loadError()) {
      <p class="alert" role="alert">{{ loadError() }}</p>
    } @else if (customer(); as c) {
      <header class="page-header">
        <div>
          <p class="muted number">{{ c.number }} · {{ c.kind }}</p>
          <h1>{{ c.name }}</h1>
        </div>
        @if (archived()) {
          <span class="badge badge-muted">Archived</span>
        }
        <span class="spacer"></span>
        @if (archived()) {
          <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="reactivate()">Reactivate</button>
        } @else {
          <a class="btn btn-secondary" [routerLink]="['/customers', c.id, 'edit']">Edit</a>
          <button class="btn btn-secondary" type="button" [disabled]="busy()" (click)="archive()">Archive</button>
        }
      </header>

      @if (actionError()) {
        <div class="alert" role="alert">
          {{ actionError() }}
          @if (outdated()) {
            <button type="button" class="btn btn-secondary" (click)="reload()">Load latest version</button>
          }
        </div>
      }
      @if (archived()) {
        <p class="notice">This customer is archived and read-only. Reactivate it to make changes.</p>
      }

      <section class="card" aria-labelledby="details-title">
        <h2 id="details-title">Details</h2>
        <dl class="details">
          <dt>Email</dt><dd>{{ c.email ?? '—' }}</dd>
          <dt>Phone</dt><dd>{{ c.phone ?? '—' }}</dd>
          @if (c.kind === 'Company') {
            <dt>VAT ID</dt><dd>{{ c.vatId ?? '—' }}</dd>
          }
          <dt>Billing address</dt>
          <dd>
            @if (addressLines().length) {
              @for (line of addressLines(); track $index) {
                <div>{{ line }}</div>
              }
            } @else {
              —
            }
          </dd>
          <dt>Last changed</dt><dd>{{ c.updatedAt | date: 'medium' }}</dd>
        </dl>
      </section>

      <section class="card" aria-labelledby="contacts-title">
        <div class="section-header">
          <h2 id="contacts-title">Contacts</h2>
          @if (!archived() && editor() === null) {
            <button class="btn btn-secondary" type="button" (click)="editor.set('new')">Add contact</button>
          }
        </div>

        @if (editor() === 'new') {
          <app-contact-form [busy]="busy()" (saved)="addContact($event)" (cancelled)="editor.set(null)" />
        }

        @if (c.contacts.length === 0 && editor() !== 'new') {
          <p class="muted">No contacts yet.</p>
        }

        <ul class="contacts">
          @for (contact of c.contacts; track contact.id) {
            <li>
              @if (editor() === contact.id) {
                <app-contact-form [contact]="contact" [busy]="busy()"
                                  (saved)="updateContact(contact, $event)" (cancelled)="editor.set(null)" />
              } @else {
                <div class="contact">
                  <div>
                    <strong>{{ fullName(contact) }}</strong>
                    @if (contact.isPrimary) {
                      <span class="badge">Primary</span>
                    }
                    @if (contact.position) {
                      <div class="muted">{{ contact.position }}</div>
                    }
                  </div>
                  <div class="muted">
                    @if (contact.email) {
                      <div><a [href]="'mailto:' + contact.email">{{ contact.email }}</a></div>
                    }
                    @if (contact.phone) {
                      <div>{{ contact.phone }}</div>
                    }
                  </div>
                  @if (!archived() && editor() === null) {
                    <div class="contact-actions">
                      <button class="btn btn-link" type="button" (click)="editor.set(contact.id)">Edit</button>
                      <button class="btn btn-link danger" type="button" [disabled]="busy()" (click)="removeContact(contact)">Remove</button>
                    </div>
                  }
                </div>
              }
            </li>
          }
        </ul>
      </section>

      @if (auth.canManageOrganization()) {
        <app-history entityType="Customer" [entityId]="c.id" />
      }
    } @else {
      <p class="muted">Loading customer…</p>
    }
  `,
  styles: `
    .back {
      display: inline-block;
      margin-bottom: var(--space-4);
      text-decoration: none;
    }
    .number {
      margin: 0 0 var(--space-1);
      font-size: 0.875rem;
    }
    .spacer {
      flex: 1;
    }
    section.card {
      margin-bottom: var(--space-6);
    }
    h2 {
      font-size: 1.125rem;
      margin-bottom: var(--space-4);
    }
    .section-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: var(--space-4);
    }
    .section-header h2 {
      margin: 0;
    }
    .details {
      display: grid;
      grid-template-columns: 10rem 1fr;
      gap: var(--space-2) var(--space-4);
      margin: 0;
    }
    .details dt {
      color: var(--color-text-muted);
    }
    .details dd {
      margin: 0;
    }
    .contacts {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    .contacts li + li {
      border-top: 1px solid var(--color-border);
    }
    .contact {
      display: grid;
      grid-template-columns: 1fr 1fr auto;
      gap: var(--space-4);
      padding: var(--space-3) 0;
      align-items: start;
    }
    .contact-actions {
      display: flex;
      gap: var(--space-2);
    }
    .danger {
      color: var(--color-danger);
    }
  `,
})
export class CustomerDetailPage implements OnInit {
  private readonly api = inject(CustomersApi);

  /** Route parameter. */
  readonly id = input.required<string>();

  protected readonly auth = inject(AuthService);
  protected readonly customer = signal<CustomerDetail | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly outdated = signal(false);
  protected readonly busy = signal(false);
  protected readonly editor = signal<ContactEditor>(null);

  protected readonly archived = computed(() => this.customer()?.status === 'Archived');
  protected readonly addressLines = computed(() => {
    const a = this.customer()?.billingAddress;
    if (!a) return [];
    const cityLine = [a.postalCode, a.city].filter(Boolean).join(' ');
    return [a.street, cityLine, a.country].filter((line): line is string => !!line);
  });

  ngOnInit(): void {
    void this.reload();
  }

  protected fullName(contact: Contact): string {
    return contact.firstName ? `${contact.firstName} ${contact.lastName}` : contact.lastName;
  }

  protected async reload(): Promise<void> {
    try {
      this.customer.set(await this.api.get(this.id()));
      this.actionError.set(null);
      this.outdated.set(false);
      this.editor.set(null);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected archive(): Promise<void> {
    return this.run((c) => this.api.archive(c));
  }

  protected reactivate(): Promise<void> {
    return this.run((c) => this.api.reactivate(c));
  }

  protected addContact(request: ContactRequest): Promise<void> {
    return this.run((c) => this.api.addContact(c, request));
  }

  protected updateContact(contact: Contact, request: ContactRequest): Promise<void> {
    return this.run((c) => this.api.updateContact(c, contact.id, request));
  }

  protected removeContact(contact: Contact): Promise<void> {
    if (!confirm(`Remove ${this.fullName(contact)} from this customer?`)) {
      return Promise.resolve();
    }
    return this.run((c) => this.api.removeContact(c, contact.id));
  }

  /** Runs a change against the version on screen and shows the result (or why it failed). */
  private async run(change: (customer: CustomerDetail) => Promise<CustomerDetail>): Promise<void> {
    const current = this.customer();
    if (!current) return;

    this.busy.set(true);
    this.actionError.set(null);
    this.outdated.set(false);
    try {
      this.customer.set(await change(current));
      this.editor.set(null);
    } catch (error) {
      this.outdated.set(error instanceof HttpErrorResponse && error.status === 412);
      this.actionError.set(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
