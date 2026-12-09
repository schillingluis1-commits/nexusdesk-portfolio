import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { AuditApi } from './audit.api';
import { ENTRY } from './audit.testing';
import { HistoryComponent } from './history.component';

describe('HistoryComponent', () => {
  const api = { list: vi.fn() };
  const settle = () => new Promise((resolve) => setTimeout(resolve));

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({ imports: [HistoryComponent], providers: [provideRouter([]), { provide: AuditApi, useValue: api }] });
  });

  async function open() {
    const fixture = TestBed.createComponent(HistoryComponent);
    fixture.componentRef.setInput('entityType', 'Customer');
    fixture.componentRef.setInput('entityId', 'c1');
    fixture.detectChanges();
    const details = fixture.nativeElement.querySelector('details') as HTMLDetailsElement;
    return { fixture, details };
  }

  it('loads nothing until it is opened', async () => {
    const { details } = await open();

    expect(details.open).toBe(false);
    expect(api.list).not.toHaveBeenCalled();
  });

  it('loads the record history on open and shows who changed which field', async () => {
    api.list.mockResolvedValue({ items: [ENTRY], nextCursor: null });
    const { fixture, details } = await open();

    details.open = true; // the browser (and jsdom) then fires 'toggle'
    await settle();
    fixture.detectChanges();

    expect(api.list).toHaveBeenCalledWith({ entityType: 'Customer', entityId: 'c1', cursor: null });
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Customer changed');
    expect(text).toContain('owner@example.com');
    expect(text).toContain('Billing address · postal code');
    expect(text).toContain('Acme GmbH');
  });

  it('appends older changes', async () => {
    api.list
      .mockResolvedValueOnce({ items: [ENTRY], nextCursor: 'next' })
      .mockResolvedValueOnce({ items: [{ ...ENTRY, id: 41, action: 'Created' }], nextCursor: null });
    const { fixture, details } = await open();
    details.open = true; // the browser (and jsdom) then fires 'toggle'
    await settle();
    fixture.detectChanges();

    (fixture.nativeElement.querySelector('details button') as HTMLButtonElement).click();
    await settle();
    fixture.detectChanges();

    expect(api.list).toHaveBeenLastCalledWith({ entityType: 'Customer', entityId: 'c1', cursor: 'next' });
    expect(fixture.nativeElement.querySelectorAll('.entries > li').length).toBe(2);
    expect(fixture.nativeElement.querySelector('details button')).toBeNull();
  });
});
