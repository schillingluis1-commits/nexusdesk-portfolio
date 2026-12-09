import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { vi } from 'vitest';
import { AuthService } from '../../core/auth/auth.service';
import { ProductFormPage } from './product-form.page';
import { ProductsApi } from './products.api';
import { PRODUCT } from './products.testing';

describe('ProductFormPage', () => {
  const api = { get: vi.fn(), create: vi.fn(), update: vi.fn(), archive: vi.fn(), reactivate: vi.fn() };
  const auth = { me: () => ({ tenant: { defaultCurrency: 'CHF' } }), canManageOrganization: () => false };

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({
      imports: [ProductFormPage],
      providers: [provideRouter([]), { provide: ProductsApi, useValue: api }, { provide: AuthService, useValue: auth }],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  const type = (root: HTMLElement, id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  const settle = () => new Promise((resolve) => setTimeout(resolve));

  async function open(id?: string) {
    const fixture = TestBed.createComponent(ProductFormPage);
    if (id) fixture.componentRef.setInput('id', id);
    await fixture.whenStable();
    await settle();
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  }

  const submit = async (fixture: { detectChanges(): void }, root: HTMLElement) => {
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();
  };

  it('creates a product in the organization currency, with numbers as numbers and the SKU upper-case', async () => {
    api.create.mockResolvedValue(PRODUCT);
    const { fixture, root } = await open();

    type(root, 'sku', ' cons-1 ');
    type(root, 'name', ' Consulting ');
    type(root, 'unitPrice', '120.5');
    type(root, 'taxRate', '19');
    await submit(fixture, root);

    expect(api.create).toHaveBeenCalledWith({
      sku: 'CONS-1',
      name: 'Consulting',
      description: null,
      unit: 'H87',
      unitPrice: 120.5,
      currency: 'CHF',
      taxRate: 19,
    });
    expect(TestBed.inject(Router).navigate).toHaveBeenCalledWith(['/products']);
  });

  it('does not submit a price with more than 4 decimal places', async () => {
    const { fixture, root } = await open();

    type(root, 'sku', 'A');
    type(root, 'name', 'B');
    type(root, 'unitPrice', '1.00001');
    type(root, 'taxRate', '19');
    await submit(fixture, root);

    expect(api.create).not.toHaveBeenCalled();
    expect(root.textContent).toContain('at most 4 decimal places');
  });

  it('shows a taken SKU at the SKU field', async () => {
    api.create.mockRejectedValue(
      new HttpErrorResponse({ status: 409, error: { status: 409, code: 'Catalog.Product.Sku.Taken', detail: 'taken' } }),
    );
    const { fixture, root } = await open();

    type(root, 'sku', 'CONS-1');
    type(root, 'name', 'Consulting');
    type(root, 'unitPrice', '1');
    type(root, 'taxRate', '0');
    await submit(fixture, root);

    expect(root.textContent).toContain('Another product already has this SKU.');
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('edits with the loaded version and offers a reload when someone else saved first', async () => {
    api.get.mockResolvedValue(PRODUCT);
    api.update.mockRejectedValue(
      new HttpErrorResponse({ status: 412, error: { status: 412, detail: 'The product was changed by someone else.' } }),
    );
    const { fixture, root } = await open('p1');

    expect(root.querySelector<HTMLInputElement>('#sku')!.value).toBe('CONS-1');
    await submit(fixture, root);

    expect(api.update).toHaveBeenCalledWith('p1', 7, expect.objectContaining({ unitPrice: 120, unit: 'HUR' }));
    expect(root.textContent).toContain('changed by someone else');
    expect(root.textContent).toContain('Load latest version');
  });

  it('makes an archived product read-only', async () => {
    api.get.mockResolvedValue(PRODUCT);
    api.archive.mockResolvedValue({ ...PRODUCT, status: 'Archived', version: 8 });
    const { fixture, root } = await open('p1');

    root.querySelector<HTMLButtonElement>('.page-header button')!.click();
    await settle();
    fixture.detectChanges();

    expect(api.archive).toHaveBeenCalledWith(PRODUCT);
    expect(root.textContent).toContain('archived and read-only');
    expect(root.querySelector<HTMLInputElement>('#name')!.disabled).toBe(true);
    expect(root.textContent).not.toContain('Save changes');
    expect(root.textContent).toContain('Reactivate');
  });
});
