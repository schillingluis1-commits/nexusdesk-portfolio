import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ProductsApi } from './products.api';
import { PRODUCT } from './products.testing';

describe('ProductsApi', () => {
  let api: ProductsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ProductsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list sends only the parameters that are set', async () => {
    const list = api.list({ search: ' wid ', status: 'archived' });

    const request = http.expectOne((r) => r.url === '/api/v1/products');
    expect(request.request.params.keys()).toEqual(['search', 'status']);
    expect(request.request.params.get('search')).toBe('wid');
    request.flush({ items: [], nextCursor: null });

    await expect(list).resolves.toEqual({ items: [], nextCursor: null });
  });

  it('update and archive send the version they are based on as If-Match', async () => {
    const update = api.update('p1', 7, { ...PRODUCT, name: 'Workshop' });
    const put = http.expectOne('/api/v1/products/p1');
    expect(put.request.method).toBe('PUT');
    expect(put.request.headers.get('If-Match')).toBe('"7"');
    put.flush({ ...PRODUCT, name: 'Workshop', version: 8 });
    await expect(update).resolves.toMatchObject({ version: 8 });

    const archive = api.archive(PRODUCT);
    const post = http.expectOne('/api/v1/products/p1/archive');
    expect(post.request.headers.get('If-Match')).toBe('"7"');
    post.flush({ ...PRODUCT, status: 'Archived' });
    await archive;
  });
});
