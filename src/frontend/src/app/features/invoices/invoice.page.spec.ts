import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { vi } from 'vitest';
import { ProductsApi } from '../products/products.api';
import { InvoicePage } from './invoice.page';
import { InvoicesApi } from './invoices.api';
import { DRAFT, ISSUED } from './invoices.testing';

describe('InvoicePage', () => {
  const api = {
    get: vi.fn(),
    updateDraft: vi.fn(),
    deleteDraft: vi.fn(),
    addLine: vi.fn(),
    updateLine: vi.fn(),
    removeLine: vi.fn(),
    issue: vi.fn(),
    recordPayment: vi.fn(),
    cancel: vi.fn(),
    xrechnung: vi.fn(),
    pdfUrl: (id: string, download = false) => `/api/v1/invoices/${id}/pdf${download ? '?download=true' : ''}`,
  };
  const products = { list: vi.fn() };

  beforeEach(() => {
    vi.resetAllMocks();
    products.list.mockResolvedValue({ items: [], nextCursor: null });
    TestBed.configureTestingModule({
      imports: [InvoicePage],
      providers: [provideRouter([]), { provide: InvoicesApi, useValue: api }, { provide: ProductsApi, useValue: products }],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => vi.unstubAllGlobals());

  const settle = () => new Promise((resolve) => setTimeout(resolve));

  async function open() {
    const fixture = TestBed.createComponent(InvoicePage);
    fixture.componentRef.setInput('id', 'i1');
    await fixture.whenStable();
    await settle();
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const click = async (text: string) => {
      const button = [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === text);
      if (!button) throw new Error(`No button "${text}"`);
      button.click();
      await settle();
      fixture.detectChanges();
    };
    return { fixture, root, click };
  }

  it('shows a draft with its lines and totals', async () => {
    api.get.mockResolvedValue(DRAFT);
    const { root } = await open();

    expect(root.querySelector('h1')!.textContent).toBe('Draft invoice');
    expect(root.textContent).toContain('Acme GmbH');
    expect(root.textContent).toContain('Consulting');
    expect(root.textContent).toContain('€238.00');
    expect(root.querySelector<HTMLInputElement>('#serviceDate')!.value).toBe('2026-12-01');
  });

  it('issues a confirmed draft and then shows the number', async () => {
    api.get.mockResolvedValue(DRAFT);
    api.issue.mockResolvedValue(ISSUED);
    vi.stubGlobal('confirm', vi.fn(() => true));
    const { root, click } = await open();

    await click('Issue invoice');

    expect(api.issue).toHaveBeenCalledWith(DRAFT);
    expect(root.querySelector('h1')!.textContent).toBe('Invoice RE-2026-00001');
    expect(root.querySelector('iframe')!.getAttribute('src')).toBe('/api/v1/invoices/i1/pdf'); // the stored PDF itself
    expect(root.querySelector<HTMLAnchorElement>('a[download]')!.getAttribute('href')).toBe('/api/v1/invoices/i1/pdf?download=true');
    expect(root.textContent).not.toContain('Delete draft');
  });

  it('does not issue when the confirmation is declined', async () => {
    api.get.mockResolvedValue(DRAFT);
    vi.stubGlobal('confirm', vi.fn(() => false));
    const { click } = await open();

    await click('Issue invoice');

    expect(api.issue).not.toHaveBeenCalled();
  });

  it('blocks issuing while the details have unsaved changes', async () => {
    api.get.mockResolvedValue(DRAFT);
    const { fixture, root } = await open();

    const notes = root.querySelector<HTMLTextAreaElement>('#notes')!;
    notes.value = 'Thanks!';
    notes.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const issue = [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Issue invoice')!;
    expect(issue.disabled).toBe(true);
    expect(root.textContent).toContain('Save the details before issuing.');
  });

  it('keeps unsaved details while a line is removed', async () => {
    api.get.mockResolvedValue(DRAFT);
    api.removeLine.mockResolvedValue({ ...DRAFT, lines: [], version: 4 });
    const { fixture, root, click } = await open();

    const notes = root.querySelector<HTMLTextAreaElement>('#notes')!;
    notes.value = 'Thanks!';
    notes.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await click('Remove');

    expect(root.textContent).toContain('No lines yet.');
    expect(root.querySelector<HTMLTextAreaElement>('#notes')!.value).toBe('Thanks!');
    expect(root.textContent).toContain('Save the details before issuing.');
  });

  it('shows why issuing failed and offers a reload on 412', async () => {
    api.get.mockResolvedValue(DRAFT);
    api.issue.mockRejectedValue(
      new HttpErrorResponse({ status: 412, error: { status: 412, detail: 'The invoice was changed by someone else.' } }),
    );
    vi.stubGlobal('confirm', vi.fn(() => true));
    const { root, click } = await open();

    await click('Issue invoice');

    expect(root.querySelector('[role="alert"]')!.textContent).toContain('changed by someone else');
    expect(root.textContent).toContain('Load latest version');
  });

  it('records a payment for the amount due by default', async () => {
    api.get.mockResolvedValue(ISSUED);
    api.recordPayment.mockResolvedValue({ ...ISSUED, status: 'Paid', amountPaid: 238, amountDue: 0 });
    const { fixture, root } = await open();

    expect(root.querySelector<HTMLInputElement>('#payment-amount')!.value).toBe('238');
    root.querySelector('.payment-form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();

    expect(api.recordPayment).toHaveBeenCalledWith(ISSUED, expect.objectContaining({ amount: 238, method: 'BankTransfer', reference: null }));
    expect(root.querySelector('.payment-form')).toBeNull();
  });

  it('saves VAT treatment, language and reference with the details', async () => {
    api.get.mockResolvedValue(DRAFT);
    api.updateDraft.mockResolvedValue({ ...DRAFT, vatTreatment: 'ReverseCharge', language: 'en', buyerReference: 'PO-1', taxes: [], version: 4 });
    const { fixture, root } = await open();

    const vat = root.querySelector<HTMLSelectElement>('#vatTreatment')!;
    vat.value = 'ReverseCharge';
    vat.dispatchEvent(new Event('change'));
    const language = root.querySelector<HTMLSelectElement>('#language')!;
    language.value = 'en';
    language.dispatchEvent(new Event('change'));
    const reference = root.querySelector<HTMLInputElement>('#buyerReference')!;
    reference.value = ' PO-1 ';
    reference.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    fixture.detectChanges();

    expect(api.updateDraft).toHaveBeenCalledWith(
      DRAFT,
      expect.objectContaining({ vatTreatment: 'ReverseCharge', language: 'en', buyerReference: 'PO-1' }),
    );
    expect(root.textContent).toContain('Reverse charge – services to an EU business');
    expect(root.querySelector('tbody td.num:nth-child(5)')!.textContent).toContain('0 %'); // no VAT charged
  });

  it('shows the small-business rule instead of a VAT choice', async () => {
    api.get.mockResolvedValue({ ...DRAFT, vatTreatment: 'SmallBusiness', taxes: [] });
    const { root } = await open();

    expect(root.querySelector('select#vatTreatment')).toBeNull();
    expect(root.querySelector<HTMLInputElement>('#vatTreatment')!.value).toContain('§ 19 UStG');
  });

  it('explains why the XRechnung is not available', async () => {
    api.get.mockResolvedValue(ISSUED);
    api.xrechnung.mockRejectedValue(
      new HttpErrorResponse({ status: 409, error: { status: 409, detail: 'This invoice can’t be sent as XRechnung because it lacks: your company email.' } }),
    );
    const { click, root } = await open();

    await click('Download XRechnung');

    expect(root.querySelector('[role="alert"]')!.textContent).toContain('lacks: your company email');
  });

  it('offers cancelling only for an unpaid issued invoice', async () => {
    api.get.mockResolvedValue({ ...ISSUED, status: 'PartiallyPaid', payments: [{ id: 'p1', amount: 10, paidOn: '2026-12-08', method: 'Cash', reference: null }] });
    const { root } = await open();

    expect(root.textContent).not.toContain('Cancel invoice');
  });
});
