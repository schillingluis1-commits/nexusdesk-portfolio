import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CustomersApi } from './customers.api';
import { CUSTOMER } from './customers.testing';

describe('CustomersApi', () => {
  let api: CustomersApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(CustomersApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list sends only the parameters that are set, with a trimmed search', async () => {
    const list = api.list({ search: '  müller ', status: 'all', cursor: null, limit: 25 });

    const request = http.expectOne((r) => r.url === '/api/v1/customers');
    expect(request.request.params.keys()).toEqual(['search', 'status', 'limit']);
    expect(request.request.params.get('search')).toBe('müller');
    request.flush({ items: [], nextCursor: null });

    await expect(list).resolves.toEqual({ items: [], nextCursor: null });
  });

  it('update sends the version it is based on as If-Match', async () => {
    const update = api.update('c1', 42, {
      kind: 'Company',
      name: 'Acme AG',
      vatId: null,
      email: null,
      phone: null,
      billingAddress: null,
    });

    const request = http.expectOne('/api/v1/customers/c1');
    expect(request.request.method).toBe('PUT');
    expect(request.request.headers.get('If-Match')).toBe('"42"');
    request.flush({ ...CUSTOMER, name: 'Acme AG', version: 43 });

    await expect(update).resolves.toMatchObject({ name: 'Acme AG', version: 43 });
  });

  it('contact changes are also based on the version on screen', async () => {
    const remove = api.removeContact(CUSTOMER, 'p1');

    const request = http.expectOne('/api/v1/customers/c1/contacts/p1');
    expect(request.request.method).toBe('DELETE');
    expect(request.request.headers.get('If-Match')).toBe('"42"');
    request.flush(CUSTOMER);

    await remove;
  });
});
