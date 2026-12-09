import { expect, test } from '@playwright/test';
import { registerOrganization } from './helpers';

test('a new organization manages a product from creation to archive', async ({ page }) => {
  await registerOrganization(page, 'E2E Catalog GmbH');

  // Empty state → create the first product.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Products' }).click();
  await expect(page.getByText('No products yet.')).toBeVisible();
  await page.getByRole('link', { name: 'Create your first product' }).click();

  await page.getByLabel('SKU').fill('cons-senior');
  await page.getByLabel('Name').fill('Senior consulting');
  await page.getByLabel('Description').fill('Billed per started hour.');
  await page.getByLabel('Net price').fill('149.5');
  await page.getByLabel('Unit').selectOption({ label: 'Hour' });
  await page.getByLabel('Tax rate (%)').fill('19');
  await expect(page.getByLabel('Currency')).toHaveValue('EUR'); // the organization's currency
  await page.getByRole('button', { name: 'Create product' }).click();

  // Back in the list: SKU upper-cased, price formatted.
  const row = page.getByRole('row').filter({ hasText: 'Senior consulting' });
  await expect(row).toContainText('CONS-SENIOR');
  await expect(row).toContainText('Hour');
  await expect(row).toContainText('€149.50');
  await expect(row).toContainText('19 %');

  // A second product may not reuse the SKU, in any spelling.
  await page.getByRole('link', { name: 'New product' }).click();
  await page.getByLabel('SKU').fill('Cons-Senior');
  await page.getByLabel('Name').fill('Duplicate');
  await page.getByLabel('Net price').fill('1');
  await page.getByLabel('Tax rate (%)').fill('7');
  await page.getByRole('button', { name: 'Create product' }).click();
  await expect(page.getByText('Another product already has this SKU.')).toBeVisible();
  await page.getByLabel('SKU').fill('WORKSHOP');
  await page.getByLabel('Name').fill('Workshop day');
  await page.getByLabel('Unit').selectOption({ label: 'Day' });
  await page.getByRole('button', { name: 'Create product' }).click();

  // Search by SKU, then edit the price.
  await page.getByPlaceholder(/Search by name or SKU/).fill('senior');
  await expect(page.getByRole('row').filter({ hasText: 'Workshop day' })).toHaveCount(0);
  await row.getByRole('link', { name: 'Senior consulting' }).click();
  await expect(page.getByLabel('Net price')).toHaveValue('149.5');
  await page.getByLabel('Net price').fill('155');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Senior consulting' })).toContainText('€155.00');

  // Archive: read-only, hidden from the default list, visible under "Archived".
  await page.getByRole('link', { name: 'Senior consulting' }).click();
  await page.getByRole('button', { name: 'Archive' }).click();
  await expect(page.getByText('This product is archived and read-only.')).toBeVisible();
  await expect(page.getByLabel('Name')).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Save changes' })).toHaveCount(0);

  await page.getByRole('link', { name: '← Products' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Workshop day' })).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Senior consulting' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Archived' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Senior consulting' })).toBeVisible();
});
