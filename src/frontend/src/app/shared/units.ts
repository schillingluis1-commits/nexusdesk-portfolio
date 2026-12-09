/**
 * Units of measure the API accepts: UN/ECE Recommendation 20 codes (required for e-invoices), with display names.
 * Must match UnitCodes.All in the backend; the API rejects any other code.
 */
export const UNITS: readonly { code: string; label: string }[] = [
  { code: 'H87', label: 'Piece' },
  { code: 'HUR', label: 'Hour' },
  { code: 'DAY', label: 'Day' },
  { code: 'WEE', label: 'Week' },
  { code: 'MON', label: 'Month' },
  { code: 'ANN', label: 'Year' },
  { code: 'KGM', label: 'Kilogram' },
  { code: 'MTR', label: 'Metre' },
  { code: 'MTK', label: 'Square metre' },
  { code: 'LTR', label: 'Litre' },
  { code: 'KWH', label: 'Kilowatt hour' },
  { code: 'LS', label: 'Lump sum' },
];

/** Display name of a unit code; the code itself for unknown ones. */
export function unitLabel(code: string): string {
  return UNITS.find((unit) => unit.code === code)?.label ?? code;
}
