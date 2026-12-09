import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

/** Navigation between the settings pages. The activity log is for owners and admins only. */
@Component({
  selector: 'app-settings-tabs',
  imports: [RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.canManageOrganization()) {
      <nav class="segmented tabs" aria-label="Settings">
        <a class="btn btn-secondary" routerLink="/settings/company" routerLinkActive="active">Company details</a>
        <a class="btn btn-secondary" routerLink="/settings/activity" routerLinkActive="active">Activity log</a>
      </nav>
    }
  `,
  styles: `
    .tabs {
      margin-bottom: var(--space-6);
    }
  `,
})
export class SettingsTabsComponent {
  protected readonly auth = inject(AuthService);
}
