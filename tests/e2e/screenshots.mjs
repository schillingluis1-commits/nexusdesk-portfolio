// Takes the README screenshots (docs/images/) from a running NexusDesk with demo data:
//   cd deploy && docker compose up -d --build && docker compose run --rm seed-demo
//   cd ../tests/e2e && node screenshots.mjs [https://localhost]
// The invoice PDF is rendered to an image with ImageMagick + Ghostscript, if installed.
import { chromium } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { mkdtemp, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const base = process.argv[2] ?? 'https://localhost';
const out = fileURLToPath(new URL('../../docs/images/', import.meta.url));

const browser = await chromium.launch();
const page = await browser.newPage({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1.5 });
const nav = page.getByRole('navigation', { name: 'Main' });
const shot = async (name) => {
  await page.waitForLoadState('networkidle');
  await page.screenshot({ path: join(out, `${name}.png`) });
  console.log(`docs/images/${name}.png`);
};

await page.goto(`${base}/login`);
await page.getByLabel('Email').fill('demo@nexusdesk.example');
await page.getByLabel('Password').fill('nexusdesk-demo-2026');
await page.getByRole('button', { name: 'Sign in' }).click();
await nav.waitFor();

// Invoice list: every state (draft, open, partly paid, paid, cancelled).
await nav.getByRole('link', { name: 'Invoices' }).click();
await page.getByRole('link', { name: /RE-\d{4}-00001/ }).waitFor();
await shot('invoices');

// The PDF of the first invoice (headless browsers can't display PDFs, so it's converted to an image).
await page.getByRole('link', { name: /RE-\d{4}-00001/ }).click();
const href = await page.getByRole('link', { name: 'Download PDF' }).getAttribute('href');
const pdf = await page.request.get(new URL(href, base).href);
const tmp = await mkdtemp(join(tmpdir(), 'nexusdesk-'));
await writeFile(join(tmp, 'invoice.pdf'), await pdf.body());
try {
  execFileSync('magick', ['-density', '130', `${join(tmp, 'invoice.pdf')}[0]`, '-background', 'white', '-alpha', 'remove',
    '-gravity', 'north', '-crop', '100%x56%+0+0', '+repage', '-bordercolor', '#d0d7de', '-border', '1', join(out, 'invoice-pdf.png')]);
  console.log('docs/images/invoice-pdf.png');
} catch {
  console.log('Skipped invoice-pdf.png (needs ImageMagick + Ghostscript).');
}

// A draft: lines from products and free text, taxes and totals, editable.
await nav.getByRole('link', { name: 'Invoices' }).click();
await page.getByRole('button', { name: 'Drafts' }).click();
await page.getByRole('row').filter({ hasText: 'Praxis am Stadtpark' }).getByRole('link').first().click();
await page.getByRole('heading', { name: 'Draft invoice' }).waitFor();
await shot('invoice-draft');

// Customer with contact and history.
await nav.getByRole('link', { name: 'Customers' }).click();
await page.getByRole('link', { name: 'Bäckerei Sonnenkorn GmbH' }).click();
await page.getByRole('heading', { name: 'Bäckerei Sonnenkorn GmbH' }).waitFor();
await shot('customer');

// Audit log: who changed what, old → new.
await nav.getByRole('link', { name: 'Settings' }).click();
await page.getByRole('link', { name: 'Activity log' }).click();
await page.getByRole('heading', { name: 'Activity log' }).waitFor();
await page.getByRole('button', { name: 'Invoices' }).click();
await shot('activity-log');

await browser.close();
