import { HttpErrorResponse } from '@angular/common/http';
import { problemCode, problemMessage } from './problem';

describe('problemMessage', () => {
  it('uses the Problem Details detail text', () => {
    const error = new HttpErrorResponse({
      status: 409,
      error: { status: 409, title: 'Conflict', detail: 'An account with this email address already exists.' },
    });

    expect(problemMessage(error)).toBe('An account with this email address already exists.');
  });

  it('explains rate limiting', () => {
    expect(problemMessage(new HttpErrorResponse({ status: 429 }))).toContain('Too many attempts');
  });

  it('explains an unreachable server', () => {
    expect(problemMessage(new HttpErrorResponse({ status: 0 }))).toContain('not reachable');
  });

  it('falls back to a generic message', () => {
    expect(problemMessage(new Error('boom'))).toBe('Something went wrong. Please try again.');
  });
});

describe('problemCode', () => {
  it('returns the stable code of a problem response', () => {
    const error = new HttpErrorResponse({ status: 409, error: { status: 409, code: 'Catalog.Product.Sku.Taken' } });

    expect(problemCode(error)).toBe('Catalog.Product.Sku.Taken');
  });

  it('is null for errors without a code', () => {
    expect(problemCode(new HttpErrorResponse({ status: 500 }))).toBeNull();
    expect(problemCode(new Error('boom'))).toBeNull();
  });
});
