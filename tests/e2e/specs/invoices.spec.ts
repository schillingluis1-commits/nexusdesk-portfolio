import { expect, test, type Page } from '@playwright/test';
import { registerOrganization } from './helpers';

const year = new Date().getFullYear();

async function newDraftFor(page: Page, customer: string): Promise<void> {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Invoices' }).click();
  await page.getByRole('link', { name: 'New invoice' }).click();
  await page.getByLabel('Who is the invoice for?').fill(customer.slice(0, 5));
  await page.getByRole('button', { name: customer }).click();
  await expect(page.getByRole('heading', { name: 'Draft invoice' })).toBeVisible();
}

test('an organization writes, issues, pays and cancels invoices', async ({ page }) => {
  page.on('dialog', (dialog) => dialog.accept()); // confirm "Issue" and "Cancel"
  await registerOrganization(page, 'E2E Billing GmbH');

  // A customer with a full address and a product to sell.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Customers' }).click();
  await page.getByRole('link', { name: 'Create your first customer' }).click();
  await page.getByLabel('Company name').fill('Kunde Nord GmbH');
  await page.getByLabel('Street').fill('Hafenstraße 5');
  await page.getByLabel('Postal code').fill('20457');
  await page.getByLabel('City').fill('Hamburg');
  await page.getByLabel('Country').fill('DE');
  await page.getByRole('button', { name: 'Create customer' }).click();
  await expect(page.getByRole('heading', { name: 'Kunde Nord GmbH' })).toBeVisible();

  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Products' }).click();
  await page.getByRole('link', { name: 'Create your first product' }).click();
  await page.getByLabel('SKU').fill('CONS');
  await page.getByLabel('Name').fill('Consulting hour');
  await page.getByLabel('Net price').fill('100');
  await page.getByLabel('Unit').selectOption({ label: 'Hour' });
  await page.getByLabel('Tax rate (%)').fill('19');
  await page.getByRole('button', { name: 'Create product' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Consulting hour' })).toBeVisible();

  // Draft: one product line (2 hours) and one free line at 7 %.
  await newDraftFor(page, 'Kunde Nord GmbH');
  await page.getByRole('button', { name: 'Add product' }).click();
  await page.getByRole('button', { name: /Consulting hour/ }).click();
  const productLine = page.getByRole('row').filter({ hasText: 'Consulting hour' });
  await expect(productLine).toContainText('€100.00');
  await productLine.getByRole('button', { name: 'Edit' }).click();
  await page.getByLabel('Quantity').fill('2');
  await page.getByRole('button', { name: 'Save line' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Consulting hour' })).toContainText('€200.00');

  await page.getByRole('button', { name: 'Add free line' }).click();
  await page.getByLabel('Description').fill('Handbook');
  await page.getByLabel('Net unit price').fill('50');
  await page.getByLabel('Tax rate (%)').fill('7');
  await page.getByRole('button', { name: 'Add line' }).click();
  const totals = page.getByRole('table', { name: 'Totals' });
  await expect(totals).toContainText('€250.00'); // net
  await expect(totals).toContainText('€38.00'); // 19 % of 200
  await expect(totals).toContainText('€3.50'); // 7 % of 50
  await expect(totals).toContainText('€291.50');

  await page.getByLabel('Service date').fill(`${year}-12-01`);
  await expect(page.getByRole('button', { name: 'Issue invoice' })).toBeDisabled(); // unsaved details
  await page.getByRole('button', { name: 'Save details' }).click();

  // Issuing needs the own company details (address + VAT ID), as German invoices must show them.
  await page.getByRole('button', { name: 'Issue invoice' }).click();
  await expect(page.getByRole('alert')).toContainText('company details are incomplete');
  const draftUrl = page.url();

  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Settings' }).click();
  await page.getByLabel('Street').fill('Lindenweg 2');
  await page.getByLabel('Postal code').fill('80331');
  await page.getByLabel('City').fill('München');
  await page.getByLabel('Country').fill('de');
  await page.getByLabel('VAT ID').fill('DE 123 456 789');
  await page.getByLabel('IBAN').fill('DE89 3704 0044 0532 0130 00');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('Saved.')).toBeVisible();
  await expect(page.getByLabel('VAT ID')).toHaveValue('DE123456789');

  // The failed attempt used no number: the invoice gets the first one.
  await page.goto(draftUrl);
  await page.getByRole('button', { name: 'Issue invoice' }).click();
  const number = `RE-${year}-00001`;
  await expect(page.getByRole('heading', { level: 1, name: `Invoice ${number}` })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Delete draft' })).toHaveCount(0);

  // The issued invoice is shown as its PDF: a ZUGFeRD e-invoice with the XML inside.
  await expect(page.locator('iframe')).toHaveAttribute('title', `Invoice ${number} (PDF)`);
  const pdf = await page.request.get(await page.getByRole('link', { name: 'Download PDF' }).getAttribute('href') as string);
  expect(pdf.headers()['content-type']).toBe('application/pdf');
  expect((await pdf.body()).toString('latin1')).toContain('factur-x.xml');

  // XRechnung needs more contact data than a PDF invoice; the page says what is missing.
  await page.getByRole('button', { name: 'Download XRechnung' }).click();
  await expect(page.getByRole('alert')).toContainText('lacks: your company email, your company phone number');

  // Partial payment, then the rest.
  await page.getByLabel('Amount').fill('100');
  await page.getByRole('button', { name: 'Record payment' }).click();
  await expect(page.getByText('Still due: €191.50')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Cancel invoice' })).toHaveCount(0); // paid in part
  await expect(page.getByLabel('Amount')).toHaveValue('191.5');
  await page.getByRole('button', { name: 'Record payment' }).click();
  await expect(page.getByText('Still due: €0.00')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Record payment' })).toHaveCount(0);

  // A second invoice is issued and cancelled: the cancellation reverses it with the next number.
  await newDraftFor(page, 'Kunde Nord GmbH');
  await page.getByRole('button', { name: 'Add free line' }).click();
  await page.getByLabel('Description').fill('Wrong amount');
  await page.getByLabel('Net unit price').fill('10');
  await page.getByLabel('Tax rate (%)').fill('19');
  await page.getByRole('button', { name: 'Add line' }).click();
  await page.getByLabel('Service date').fill(`${year}-12-02`);
  await page.getByRole('button', { name: 'Save details' }).click();
  await page.getByRole('button', { name: 'Issue invoice' }).click();
  await expect(page.getByRole('heading', { level: 1, name: `Invoice RE-${year}-00002` })).toBeVisible();
  await page.getByRole('button', { name: 'Cancel invoice' }).click();
  await expect(page.getByText(`Cancelled by cancellation invoice RE-${year}-00003.`)).toBeVisible();
  await page.getByRole('link', { name: `RE-${year}-00003` }).click();
  await expect(page.getByRole('heading', { level: 1, name: `Cancellation RE-${year}-00003` })).toBeVisible();
  await expect(page.locator('iframe')).toHaveAttribute('title', `Cancellation RE-${year}-00003 (PDF)`);

  // The list: filters by state.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Invoices' }).click();
  await expect(page.getByRole('row')).toHaveCount(4); // header + 3 documents
  await page.getByRole('button', { name: 'Paid' }).click();
  await expect(page.getByRole('row').filter({ hasText: number })).toBeVisible();
  await expect(page.getByRole('row')).toHaveCount(2);
  await page.getByRole('button', { name: 'Cancelled' }).click();
  await expect(page.getByRole('row')).toHaveCount(3); // original + cancellation
});
