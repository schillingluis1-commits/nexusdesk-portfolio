import { ProductDetail } from '../../core/api/api.types';

/** Sample product for specs. */
export const PRODUCT: ProductDetail = {
  id: 'p1',
  sku: 'CONS-1',
  name: 'Consulting',
  description: null,
  unit: 'HUR',
  unitPrice: 120,
  currency: 'EUR',
  taxRate: 19,
  status: 'Active',
  createdAt: '2026-12-08T10:00:00Z',
  updatedAt: '2026-12-08T10:00:00Z',
  version: 7,
};
