import { defineConfig, devices } from '@playwright/test';

const ci = !!process.env['CI'];
// Set to test a running deployment instead, e.g. E2E_BASE_URL=https://localhost (deploy/compose.yaml).
const deployedUrl = process.env['E2E_BASE_URL'];

/**
 * Starts (or, locally, reuses) the API on :5080 and the Angular dev server on :4200,
 * or tests the deployment at E2E_BASE_URL (its local certificate is accepted).
 * The API needs a database: locally the docker compose Postgres with user-secrets,
 * in CI the connection string from the environment (see .github/workflows/ci.yml).
 */
export default defineConfig({
  testDir: './specs',
  fullyParallel: true,
  forbidOnly: ci,
  retries: ci ? 1 : 0,
  reporter: ci ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: deployedUrl ?? 'http://localhost:4200',
    ignoreHTTPSErrors: !!deployedUrl,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: deployedUrl ? [] : [
    {
      command: 'dotnet run --project ../../src/backend/NexusDesk.Api --no-launch-profile',
      url: 'http://localhost:5080/health/ready',
      reuseExistingServer: !ci,
      timeout: 180_000,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ASPNETCORE_URLS: 'http://localhost:5080',
        // Every test registers a new organization; keep the per-IP auth limit out of the way.
        RateLimiting__AuthenticationPermitsPerMinute: '1000',
      },
    },
    {
      command: 'npm start --prefix ../../src/frontend',
      url: 'http://localhost:4200',
      reuseExistingServer: !ci,
      timeout: 180_000,
    },
  ],
});
