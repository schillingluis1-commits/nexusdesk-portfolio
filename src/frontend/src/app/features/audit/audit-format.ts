import { AuditEntry } from '../../core/api/api.types';

const ACTIONS: Record<string, string> = { Created: 'created', Updated: 'changed', Deleted: 'deleted' };
const PART_ACTIONS: Record<string, string> = { Created: 'added', Updated: 'changed', Deleted: 'removed' };
const PARTS: Record<string, string> = {
  Contact: 'Contact',
  Line: 'Invoice line',
  Payment: 'Payment',
  Document: 'Stored document',
  Member: 'Member',
};
const ENTITIES: Record<string, string> = {
  Customer: 'Customer',
  Product: 'Product',
  Invoice: 'Invoice',
  Company: 'Company details',
};

/** "Customer created", "Contact added", "Invoice line removed" – what happened, in words. */
export function describeEntry(entry: AuditEntry): string {
  if (entry.part) {
    return `${PARTS[entry.part] ?? entry.part} ${PART_ACTIONS[entry.action] ?? entry.action.toLowerCase()}`;
  }
  return `${ENTITIES[entry.entityType] ?? entry.entityType} ${ACTIONS[entry.action] ?? entry.action.toLowerCase()}`;
}

/** "billingAddress.postalCode" → "Billing address · postal code". */
export function fieldLabel(field: string): string {
  return field
    .split('.')
    .map((part) => part.replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase())
    .join(' · ')
    .replace(/^./, (first) => first.toUpperCase());
}

/** A stored value for display: empty values as a dash, booleans as yes/no. */
export function displayValue(value: string | null): string {
  if (value === null || value === '') {
    return '—';
  }
  if (value === 'true' || value === 'false') {
    return value === 'true' ? 'yes' : 'no';
  }
  return value;
}

/** Link to the changed record, or null when there is no page for it (deleted drafts still link and show "not found"). */
export function entityLink(entry: AuditEntry): string[] | null {
  switch (entry.entityType) {
    case 'Customer':
      return ['/customers', entry.entityId];
    case 'Product':
      return ['/products', entry.entityId];
    case 'Invoice':
      return entry.action === 'Deleted' && !entry.part ? null : ['/invoices', entry.entityId];
    case 'Company':
      return ['/settings/company'];
    default:
      return null;
  }
}

