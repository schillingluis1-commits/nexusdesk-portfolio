import { expect, test } from '@playwright/test';
import { registerOrganization, signIn } from './helpers';

test('a new organization manages a customer from creation to archive', async ({ page }) => {
  await registerOrganization(page, 'E2E Workflow GmbH');

  // Empty state → create the first customer.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Customers' }).click();
  await expect(page.getByText('No customers yet.')).toBeVisible();
  await page.getByRole('link', { name: 'Create your first customer' }).click();

  await page.getByLabel('Company name').fill('Müller & Söhne GmbH');
  await page.getByLabel('Email').fill('info@mueller.example');
  await page.getByLabel('City').fill('Hamburg');
  await page.getByLabel('Country').fill('de');
  await page.getByRole('button', { name: 'Create customer' }).click();

  // Detail page with the automatically assigned number.
  await expect(page.getByRole('heading', { name: 'Müller & Söhne GmbH' })).toBeVisible();
  await expect(page.getByText('C-00001 · Company')).toBeVisible();
  await expect(page.getByText('DE', { exact: true })).toBeVisible();

  // Add a primary contact.
  await page.getByRole('button', { name: 'Add contact' }).click();
  await page.getByLabel('First name').fill('Max');
  await page.getByLabel('Last name').fill('Müller');
  await page.getByLabel('Position').fill('Purchasing');
  await page.getByLabel('Primary contact').check();
  await page.getByRole('button', { name: 'Add contact' }).click();
  await expect(page.getByRole('listitem').filter({ hasText: 'Max Müller' }).getByText('Primary')).toBeVisible();

  // Edit the master data.
  await page.getByRole('link', { name: 'Edit' }).click();
  await page.getByLabel('Company name').fill('Müller & Söhne AG');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('heading', { name: 'Müller & Söhne AG' })).toBeVisible();

  // The history shows who renamed it, from what to what (owners and admins only).
  await page.getByText('History', { exact: true }).click();
  const rename = page.locator('.entries > li').filter({ hasText: 'Customer changed' });
  await expect(rename.getByRole('row', { name: /Name/ })).toContainText('Müller & Söhne GmbH');
  await expect(rename.getByRole('row', { name: /Name/ })).toContainText('Müller & Söhne AG');
  await expect(page.locator('.entries > li').filter({ hasText: 'Contact added' })).toContainText('Müller');

  // Find it in the list by city, with its primary contact.
  await page.getByRole('link', { name: '← Customers' }).click();
  await page.getByPlaceholder(/Search by name/).fill('hamb');
  const row = page.getByRole('row').filter({ hasText: 'Müller & Söhne AG' });
  await expect(row).toContainText('Max Müller');
  await expect(row).toContainText('C-00001');

  // Archive: read-only, hidden from the default list, visible under "Archived".
  await row.getByRole('link', { name: 'Müller & Söhne AG' }).click();
  await page.getByRole('button', { name: 'Archive' }).click();
  await expect(page.getByText('This customer is archived and read-only.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);

  await page.getByRole('link', { name: '← Customers' }).click();
  await expect(page.getByText('No customers yet.')).toBeVisible();
  await page.getByRole('button', { name: 'Archived' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Müller & Söhne AG' })).toBeVisible();

  // The organization's activity log lists every change, newest first, with a link to the customer.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Settings' }).click();
  await page.getByRole('link', { name: 'Activity log' }).click();
  await expect(page.getByRole('heading', { name: 'Activity log' })).toBeVisible();
  const newest = page.locator('.entries > li').first();
  await expect(newest).toContainText('Customer changed');
  await expect(newest).toContainText('Archived');
  await newest.getByRole('link', { name: 'C-00001 Müller & Söhne AG' }).click();
  await expect(page.getByRole('heading', { name: 'Müller & Söhne AG' })).toBeVisible();
});

test('an edit based on an outdated version is refused instead of overwriting a colleague', async ({ browser }) => {
  const alice = await browser.newPage();
  const { email } = await registerOrganization(alice, 'E2E Conflict GmbH');
  await alice.goto('/customers/new');
  await alice.getByLabel('Company name').fill('Shared Customer');
  await alice.getByRole('button', { name: 'Create customer' }).click();
  await expect(alice.getByRole('heading', { name: 'Shared Customer' })).toBeVisible();
  const customerUrl = alice.url();

  // A colleague (same account, second browser session) opens the edit form too.
  const colleagueContext = await browser.newContext();
  const colleague = await colleagueContext.newPage();
  await signIn(colleague, email);
  await colleague.goto(`${customerUrl}/edit`);
  await expect(colleague.getByLabel('Company name')).toHaveValue('Shared Customer');

  // Alice saves first.
  await alice.getByRole('link', { name: 'Edit' }).click();
  await alice.getByLabel('Company name').fill('Renamed by Alice');
  await alice.getByRole('button', { name: 'Save changes' }).click();
  await expect(alice.getByRole('heading', { name: 'Renamed by Alice' })).toBeVisible();

  // The colleague's save is based on the old version: refused, with a way to load the latest one.
  await colleague.getByLabel('Phone').fill('+49 40 123456');
  await colleague.getByRole('button', { name: 'Save changes' }).click();
  await expect(colleague.getByRole('alert')).toContainText('changed by someone else');
  await colleague.getByRole('button', { name: 'Load latest version' }).click();
  await expect(colleague.getByLabel('Company name')).toHaveValue('Renamed by Alice');

  await colleagueContext.close();
});
