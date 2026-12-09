import { describeEntry, displayValue, entityLink, fieldLabel } from './audit-format';
import { ENTRY } from './audit.testing';

describe('audit format', () => {
  it('describes what happened to a record or one of its parts', () => {
    expect(describeEntry(ENTRY)).toBe('Customer changed');
    expect(describeEntry({ ...ENTRY, action: 'Created' })).toBe('Customer created');
    expect(describeEntry({ ...ENTRY, part: 'Contact', action: 'Created' })).toBe('Contact added');
    expect(describeEntry({ ...ENTRY, entityType: 'Invoice', part: 'Line', action: 'Deleted' })).toBe('Invoice line removed');
    expect(describeEntry({ ...ENTRY, entityType: 'Company' })).toBe('Company details changed');
  });

  it('turns field paths into readable labels', () => {
    expect(fieldLabel('name')).toBe('Name');
    expect(fieldLabel('billingAddress.postalCode')).toBe('Billing address · postal code');
    expect(fieldLabel('sha256')).toBe('Sha256');
  });

  it('shows empty values as a dash and flags as yes/no', () => {
    expect(displayValue(null)).toBe('—');
    expect(displayValue('')).toBe('—');
    expect(displayValue('true')).toBe('yes');
    expect(displayValue('12.5')).toBe('12.5');
  });

  it('links to the changed record, but not to a deleted draft', () => {
    expect(entityLink(ENTRY)).toEqual(['/customers', 'c1']);
    expect(entityLink({ ...ENTRY, entityType: 'Invoice', action: 'Deleted' })).toBeNull();
    expect(entityLink({ ...ENTRY, entityType: 'Invoice', part: 'Line', action: 'Deleted' })).toEqual(['/invoices', 'c1']);
  });
});
