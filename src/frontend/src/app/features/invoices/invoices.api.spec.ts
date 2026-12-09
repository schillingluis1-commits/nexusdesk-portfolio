import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { InvoicesApi } from './invoices.api';
import { DRAFT, ISSUED } from './invoices.testing';

describe('InvoicesApi', () => {
  let api: InvoicesApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(InvoicesApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list leaves out the "all" filter and empty search', async () => {
    const list = api.list({ search: '  ', status: 'all' });

    const request = http.expectOne((r) => r.url === '/api/v1/invoices');
    expect(request.request.params.keys()).toEqual([]);
    request.flush({ items: [], nextCursor: null });
    await list;
  });

  it('list sends status, search and cursor', async () => {
    const list = api.list({ search: ' RE-2026 ', status: 'open', cursor: 'abc' });

    const request = http.expectOne((r) => r.url === '/api/v1/invoices');
    expect(request.request.params.get('search')).toBe('RE-2026');
    expect(request.request.params.get('status')).toBe('open');
    expect(request.request.params.get('cursor')).toBe('abc');
    request.flush({ items: [], nextCursor: null });
    await list;
  });

  it('turns an XRechnung error (sent as Blob) back into a readable problem', async () => {
    const download = api.xrechnung(ISSUED);
    const request = http.expectOne('/api/v1/invoices/i1/xrechnung');
    request.flush(new Blob([JSON.stringify({ status: 409, detail: 'lacks: the customer’s email' })], { type: 'application/problem+json' }), {
      status: 409,
      statusText: 'Conflict',
    });

    await expect(download).rejects.toMatchObject({ status: 409, error: { detail: 'lacks: the customer’s email' } });
  });

  it('names the XRechnung download after the invoice number', async () => {
    const download = api.xrechnung(ISSUED);
    http.expectOne('/api/v1/invoices/i1/xrechnung').flush(new Blob(['<xml/>']));

    await expect(download).resolves.toMatchObject({ fileName: 'RE-2026-00001.xml' });
  });

  it('changes send the version on screen as If-Match', async () => {
    const issue = api.issue(DRAFT);
    const post = http.expectOne('/api/v1/invoices/i1/issue');
    expect(post.request.method).toBe('POST');
    expect(post.request.headers.get('If-Match')).toBe('"3"');
    post.flush(ISSUED);
    await expect(issue).resolves.toMatchObject({ number: 'RE-2026-00001' });

    const remove = api.removeLine(DRAFT, 'l1');
    const del = http.expectOne('/api/v1/invoices/i1/lines/l1');
    expect(del.request.method).toBe('DELETE');
    expect(del.request.headers.get('If-Match')).toBe('"3"');
    del.flush({ ...DRAFT, lines: [] });
    await remove;

    const pay = api.recordPayment(ISSUED, { amount: 238, paidOn: '2026-12-08', method: 'BankTransfer', reference: null });
    const payment = http.expectOne('/api/v1/invoices/i1/payments');
    expect(payment.request.headers.get('If-Match')).toBe('"4"');
    expect(payment.request.body).toEqual({ amount: 238, paidOn: '2026-12-08', method: 'BankTransfer', reference: null });
    payment.flush({ ...ISSUED, status: 'Paid' });
    await pay;
  });
});
