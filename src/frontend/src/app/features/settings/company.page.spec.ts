import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { Company } from '../../core/api/api.types';
import { AuthService } from '../../core/auth/auth.service';
import { CompanyApi } from './company.api';
import { CompanyPage } from './company.page';

const COMPANY: Company = {
  name: 'Muster GmbH',
  street: null,
  postalCode: null,
  city: null,
  country: null,
  vatId: null,
  taxNumber: null,
  email: null,
  phone: null,
  iban: null,
  bic: null,
  bankName: null,
  smallBusiness: false,
  defaultCurrency: 'EUR',
  version: 5,
};

describe('CompanyPage', () => {
  const api = { get: vi.fn(), update: vi.fn() };
  let role = 'Owner';
  const auth = { me: () => ({ role }), canManageOrganization: () => ['Owner', 'Admin'].includes(role) };

  beforeEach(() => {
    vi.resetAllMocks();
    role = 'Owner';
    TestBed.configureTestingModule({
      imports: [CompanyPage],
      providers: [provideRouter([]), { provide: CompanyApi, useValue: api }, { provide: AuthService, useValue: auth }],
    });
  });

  const settle = () => new Promise((resolve) => setTimeout(resolve));

  async function open() {
    api.get.mockResolvedValue(COMPANY);
    const fixture = TestBed.createComponent(CompanyPage);
    await fixture.whenStable();
    await settle();
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  }

  const type = (root: HTMLElement, id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  it('saves with the loaded version, empty fields as null and the country upper-case', async () => {
    api.update.mockResolvedValue({ ...COMPANY, version: 6 });
    const { fixture, root } = await open();

    type(root, 'street', ' Lindenweg 2 ');
    type(root, 'country', 'de');
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();

    expect(api.update).toHaveBeenCalledWith(5, expect.objectContaining({ name: 'Muster GmbH', street: 'Lindenweg 2', country: 'DE', vatId: null }));
    expect(root.textContent).toContain('Saved.');
  });

  it('is read-only for members', async () => {
    role = 'Member';
    const { root } = await open();

    expect(root.textContent).toContain('Only owners and admins');
    expect(root.querySelector<HTMLInputElement>('#name')!.disabled).toBe(true);
  });
});
