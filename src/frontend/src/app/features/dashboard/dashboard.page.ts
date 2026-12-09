import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith } from 'rxjs';
import { Member } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';

type MembersState =
  | { status: 'loading' }
  | { status: 'loaded'; members: Member[] }
  | { status: 'error' };

/** Landing page after sign-in: entry points into the modules and the organization's members. */
@Component({
  selector: 'app-dashboard-page',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.me(); as me) {
      <h1>Welcome, {{ me.displayName }}</h1>
      <p class="lead">You're working in <strong>{{ me.tenant.name }}</strong>.</p>
    }

    <nav class="tiles" aria-label="Modules">
      <a class="card tile" routerLink="/customers">
        <strong>Customers</strong>
        <span class="muted">Companies and people you work with, and their contacts.</span>
      </a>
      <a class="card tile" routerLink="/products">
        <strong>Products</strong>
        <span class="muted">What you sell: articles and services with price and tax rate.</span>
      </a>
      <a class="card tile" routerLink="/invoices">
        <strong>Invoices</strong>
        <span class="muted">Write, issue and track invoices; record payments.</span>
      </a>
      <a class="card tile" routerLink="/settings/company">
        <strong>Company details</strong>
        <span class="muted">Address, tax and bank details printed on your invoices.</span>
      </a>
    </nav>

    <section class="card" aria-labelledby="members-title">
      <h2 id="members-title">Members</h2>
      @switch (members().status) {
        @case ('loading') {
          <p class="muted">Loading members…</p>
        }
        @case ('error') {
          <p class="alert" role="alert">Members could not be loaded.</p>
        }
        @case ('loaded') {
          <table>
            <thead>
              <tr><th scope="col">Name</th><th scope="col">Email</th><th scope="col">Role</th><th scope="col">Joined</th></tr>
            </thead>
            <tbody>
              @for (member of loadedMembers(); track member.userId) {
                <tr>
                  <td>{{ member.displayName }}</td>
                  <td>{{ member.email }}</td>
                  <td>{{ member.role }}</td>
                  <td>{{ member.joinedAt | date: 'mediumDate' }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      }
    </section>
  `,
  styles: `
    h1 {
      margin-bottom: var(--space-2);
    }
    .lead {
      margin: 0 0 var(--space-6);
      color: var(--color-text-muted);
    }
    .tiles {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
      gap: var(--space-4);
      margin-bottom: var(--space-6);
    }
    .tile {
      display: grid;
      gap: var(--space-1);
      text-decoration: none;
      color: inherit;
    }
    .tile:hover {
      border-color: var(--color-primary);
    }
    h2 {
      font-size: 1.125rem;
      margin-bottom: var(--space-4);
    }
    .muted {
      color: var(--color-text-muted);
    }
    table {
      width: 100%;
      border-collapse: collapse;
    }
    th,
    td {
      text-align: left;
      padding: var(--space-2) var(--space-3);
      border-bottom: 1px solid var(--color-border);
    }
    th {
      font-size: 0.8125rem;
      color: var(--color-text-muted);
      font-weight: 600;
    }
  `,
})
export class DashboardPage {
  protected readonly auth = inject(AuthService);

  protected readonly members = toSignal(
    inject(HttpClient)
      .get<Member[]>('/api/v1/tenant/members')
      .pipe(
        map((members): MembersState => ({ status: 'loaded', members })),
        startWith<MembersState>({ status: 'loading' }),
        catchError(() => of<MembersState>({ status: 'error' })),
      ),
    { requireSync: true },
  );

  protected loadedMembers(): Member[] {
    const state = this.members();
    return state.status === 'loaded' ? state.members : [];
  }
}
