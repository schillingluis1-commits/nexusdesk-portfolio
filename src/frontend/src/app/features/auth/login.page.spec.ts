import { safeReturnUrl } from './login.page';

describe('safeReturnUrl', () => {
  it.each([
    ['/customers', '/customers'],
    ['/invoices/42?tab=lines', '/invoices/42?tab=lines'],
    [undefined, '/'],
    ['', '/'],
    ['https://evil.example', '/'],
    ['//evil.example', '/'],
    ['javascript:alert(1)', '/'],
  ])('%s → %s', (input, expected) => {
    expect(safeReturnUrl(input)).toBe(expected);
  });
});
