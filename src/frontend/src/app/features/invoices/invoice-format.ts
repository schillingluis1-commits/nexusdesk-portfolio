import { InvoiceSummary, VatTreatment } from '../../core/api/api.types';

/** Today as an ISO date ("2026-12-08") in the user's time zone, for date inputs. */
export function todayIso(now = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** Issued, not fully paid and past its due date. */
export function isOverdue(invoice: Pick<InvoiceSummary, 'amountDue' | 'dueDate'>, today = todayIso()): boolean {
  return invoice.amountDue > 0 && invoice.dueDate !== null && invoice.dueDate < today;
}

/** Display text for an invoice status (and kind). */
export function statusLabel(invoice: Pick<InvoiceSummary, 'kind' | 'status' | 'amountDue' | 'dueDate'>): string {
  if (invoice.kind === 'Cancellation') return 'Cancellation';
  if (isOverdue(invoice)) return 'Overdue';
  switch (invoice.status) {
    case 'PartiallyPaid':
      return 'Partially paid';
    case 'Issued':
      return 'Open';
    default:
      return invoice.status;
  }
}

/**
 * VAT treatments a user can choose for a draft. "SmallBusiness" is not among them: it follows from the company
 * setting (§ 19 UStG) and is then the only possible treatment.
 */
export const VAT_TREATMENTS: { value: VatTreatment; label: string }[] = [
  { value: 'Standard', label: 'German VAT (per line)' },
  { value: 'ReverseCharge', label: 'Reverse charge – services to an EU business' },
  { value: 'IntraCommunitySupply', label: 'Intra-EU supply – goods to an EU business' },
  { value: 'Export', label: 'Export – goods outside the EU' },
];

export function vatTreatmentLabel(treatment: string): string {
  if (treatment === 'SmallBusiness') return 'No VAT – small business (§ 19 UStG)';
  return VAT_TREATMENTS.find((t) => t.value === treatment)?.label ?? treatment;
}
