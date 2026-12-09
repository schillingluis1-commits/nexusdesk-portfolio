import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuditApi } from './audit.api';

describe('AuditApi', () => {
  let api: AuditApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(AuditApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends only the filters that are set', async () => {
    const all = api.list();
    const request = http.expectOne((r) => r.url === '/api/v1/audit');
    expect(request.request.params.keys()).toEqual([]);
    request.flush({ items: [], nextCursor: null });
    await all;

    const history = api.list({ entityType: 'Invoice', entityId: 'i1', cursor: 'abc' });
    const filtered = http.expectOne((r) => r.url === '/api/v1/audit');
    expect(filtered.request.params.get('entityType')).toBe('Invoice');
    expect(filtered.request.params.get('entityId')).toBe('i1');
    expect(filtered.request.params.get('cursor')).toBe('abc');
    filtered.flush({ items: [], nextCursor: null });
    await history;
  });
});
