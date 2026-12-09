import { AuditEntry } from '../../core/api/api.types';

/** An audit entry for tests: a customer renamed by an owner. */
export const ENTRY: AuditEntry = {
  id: 42,
  occurredAt: '2026-12-09T10:15:00Z',
  userName: 'owner@example.com',
  entityType: 'Customer',
  entityId: 'c1',
  entityLabel: 'C-00001 Acme GmbH',
  part: null,
  action: 'Updated',
  changes: [
    { field: 'name', old: 'Acme', new: 'Acme GmbH' },
    { field: 'billingAddress.postalCode', old: null, new: '20095' },
  ],
};
