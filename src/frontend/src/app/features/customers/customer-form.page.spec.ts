import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { vi } from 'vitest';
import { CustomerFormPage } from './customer-form.page';
import { CUSTOMER } from './customers.testing';
import { CustomersApi } from './customers.api';

describe('CustomerFormPage', () => {
  const api = { get: vi.fn(), create: vi.fn(), update: vi.fn() };

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({
      imports: [CustomerFormPage],
      providers: [provideRouter([]), { provide: CustomersApi, useValue: api }],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  const type = (root: HTMLElement, id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  const settle = () => new Promise((resolve) => setTimeout(resolve));

  it('creates a customer, sending blank fields as null and the country upper-case', async () => {
    api.create.mockResolvedValue(CUSTOMER);
    const fixture = TestBed.createComponent(CustomerFormPage);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    type(root, 'name', '  Acme GmbH ');
    type(root, 'city', 'Berlin');
    type(root, 'country', 'de');
    type(root, 'vatId', '   ');
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api.create).toHaveBeenCalledWith({
      kind: 'Company',
      name: 'Acme GmbH',
      email: null,
      phone: null,
      vatId: null,
      language: 'de',
      billingAddress: { street: null, postalCode: null, city: 'Berlin', country: 'DE' },
    });
    expect(TestBed.inject(Router).navigate).toHaveBeenCalledWith(['/customers', 'c1']);
  });

  it('does not submit without a name', async () => {
    const fixture = TestBed.createComponent(CustomerFormPage);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();

    expect(api.create).not.toHaveBeenCalled();
    expect(root.textContent).toContain('Enter a name');
  });

  it('edits with the loaded version and offers a reload when someone else saved first', async () => {
    api.get.mockResolvedValue(CUSTOMER);
    api.update.mockRejectedValue(
      new HttpErrorResponse({ status: 412, error: { status: 412, detail: 'The customer was changed by someone else.' } }),
    );
    const fixture = TestBed.createComponent(CustomerFormPage);
    fixture.componentRef.setInput('id', 'c1');
    await fixture.whenStable();
    await settle();
    const root = fixture.nativeElement as HTMLElement;

    expect(root.querySelector<HTMLInputElement>('#name')!.value).toBe('Acme GmbH');
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();

    expect(api.update).toHaveBeenCalledWith('c1', 42, expect.objectContaining({ name: 'Acme GmbH' }));
    expect(root.textContent).toContain('changed by someone else');
    expect(root.textContent).toContain('Load latest version');
  });
});
