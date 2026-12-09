import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.unavailable()) {
      <div class="server-banner" role="alert">
        NexusDesk can't reach its server. Is the backend running?
        <button type="button" class="btn" (click)="reload()">Try again</button>
      </div>
    }
    <router-outlet />
  `,
})
export class App {
  protected readonly auth = inject(AuthService);

  protected reload(): void {
    location.reload();
  }
}
