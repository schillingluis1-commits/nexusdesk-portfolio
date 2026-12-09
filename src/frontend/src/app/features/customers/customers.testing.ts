import { CustomerDetail } from '../../core/api/api.types';

/** Sample customer for specs. */
export const CUSTOMER: CustomerDetail = {
  id: 'c1',
  number: 'C-00001',
  kind: 'Company',
  name: 'Acme GmbH',
  vatId: null,
  language: 'de',
  email: null,
  phone: null,
  billingAddress: { street: null, postalCode: null, city: 'Berlin', country: 'DE' },
  status: 'Active',
  createdAt: '2026-12-08T10:00:00Z',
  updatedAt: '2026-12-08T10:00:00Z',
  version: 42,
  contacts: [],
};
