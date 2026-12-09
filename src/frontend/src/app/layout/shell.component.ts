import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from '../core/auth/auth.service';

/** Frame around every signed-in page: header with organization, user and sign-out. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="topbar">
      <a class="brand" routerLink="/">NexusDesk</a>
      @if (auth.me(); as me) {
        <span class="org" title="Current organization">{{ me.tenant.name }}</span>
        <nav aria-label="Main">
          <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Dashboard</a>
          <a routerLink="/customers" routerLinkActive="active">Customers</a>
          <a routerLink="/products" routerLinkActive="active">Products</a>
          <a routerLink="/invoices" routerLinkActive="active">Invoices</a>
          <a routerLink="/settings/company" [class.active]="inSettings()">Settings</a>
        </nav>
        <span class="spacer"></span>
        <span class="user">{{ me.displayName }} <small>({{ me.role }})</small></span>
        <button class="btn btn-secondary" type="button" (click)="signOut()">Sign out</button>
      }
    </header>
    <main class="content">
      <router-outlet />
    </main>
  `,
  styles: `
    .topbar {
      display: flex;
      align-items: center;
      gap: var(--space-4);
      padding: var(--space-3) var(--space-6);
      background: var(--color-surface);
      border-bottom: 1px solid var(--color-border);
    }
    .brand {
      text-decoration: none;
      font-size: 1.125rem;
    }
    .org {
      padding-left: var(--space-4);
      border-left: 1px solid var(--color-border);
      font-weight: 600;
    }
    nav {
      display: flex;
      gap: var(--space-1);
      margin-left: var(--space-4);
    }
    nav a {
      padding: var(--space-1) var(--space-3);
      border-radius: var(--radius);
      text-decoration: none;
      color: var(--color-text-muted);
      font-weight: 600;
    }
    nav a:hover {
      color: var(--color-text);
    }
    nav a.active {
      color: var(--color-primary);
      background: var(--color-primary-soft);
    }
    .spacer {
      flex: 1;
    }
    .user small {
      color: var(--color-text-muted);
    }
    .content {
      max-width: 72rem;
      margin: 0 auto;
      padding: var(--space-8) var(--space-6);
    }
  `,
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );
  /** "Settings" stays highlighted on all settings pages (company details, activity log). */
  protected readonly inSettings = computed(() => this.url().startsWith('/settings'));

  protected async signOut(): Promise<void> {
    await this.auth.logout();
    await this.router.navigateByUrl('/login');
  }
}
