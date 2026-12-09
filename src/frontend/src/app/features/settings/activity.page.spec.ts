import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { AuthService } from '../../core/auth/auth.service';
import { AuditApi } from '../audit/audit.api';
import { ENTRY } from '../audit/audit.testing';
import { ActivityPage } from './activity.page';

describe('ActivityPage', () => {
  const api = { list: vi.fn() };
  let canManage = true;
  const auth = { canManageOrganization: () => canManage };
  const settle = () => new Promise((resolve) => setTimeout(resolve));

  beforeEach(() => {
    vi.resetAllMocks();
    canManage = true;
    TestBed.configureTestingModule({
      imports: [ActivityPage],
      providers: [provideRouter([]), { provide: AuditApi, useValue: api }, { provide: AuthService, useValue: auth }],
    });
  });

  it('shows the organization log with a link to each record', async () => {
    api.list.mockResolvedValue({ items: [ENTRY], nextCursor: null });
    const fixture = TestBed.createComponent(ActivityPage);
    fixture.detectChanges();
    await settle();
    fixture.detectChanges();

    expect(api.list).toHaveBeenCalledWith({ entityType: undefined, cursor: null });
    const link = fixture.nativeElement.querySelector('.entries a') as HTMLAnchorElement;
    expect(link.textContent).toContain('C-00001 Acme GmbH');
    expect(link.getAttribute('href')).toBe('/customers/c1');
  });

  it('filters by kind of record', async () => {
    api.list.mockResolvedValue({ items: [], nextCursor: null });
    const fixture = TestBed.createComponent(ActivityPage);
    fixture.detectChanges();
    await settle();

    const invoices = [...fixture.nativeElement.querySelectorAll('.filter button')].find(
      (b) => (b as HTMLElement).textContent!.trim() === 'Invoices',
    ) as HTMLButtonElement;
    invoices.click();
    await settle();
    fixture.detectChanges();

    expect(api.list).toHaveBeenLastCalledWith({ entityType: 'Invoice', cursor: null });
    expect(invoices.getAttribute('aria-pressed')).toBe('true');
    expect(fixture.nativeElement.textContent).toContain('No changes recorded yet.');
  });

  it('is not loaded for members', async () => {
    canManage = false;
    const fixture = TestBed.createComponent(ActivityPage);
    fixture.detectChanges();
    await settle();

    expect(api.list).not.toHaveBeenCalled();
    expect(fixture.nativeElement.textContent).toContain('Only owners and admins can see the activity log.');
  });
});
