import { join } from 'node:path';
import { defineConfig, devices } from '@playwright/test';

/**
 * Playwright harness (T10.01; design Security "Demo build and Playwright host" Q-02, HLD-8.3, NFR-18).
 * Local only, not in CI. Run the build steps first (README, task proof):
 *   npm run build --prefix src/frontend; dotnet build src/backend/ProtectYou.Api -c Release
 * The demo password comes from the environment (`Demo__Password`), never from a file in the repo.
 */
const baseURL = 'http://localhost:5080';
const apiProject = join(__dirname, '../backend/ProtectYou.Api');

export default defineConfig({
  testDir: '../../tests/e2e',
  testMatch: /.*\.spec\.ts/,
  globalSetup: '../../tests/e2e/global-setup.ts',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL,
    viewport: { width: 1280, height: 720 },
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1280, height: 720 } } },
    { name: 'msedge', use: { ...devices['Desktop Edge'], channel: 'msedge', viewport: { width: 1280, height: 720 } } },
  ],
  webServer: {
    command: `dotnet run --project "${apiProject}" -c Release --no-build --no-launch-profile`,
    env: { ASPNETCORE_ENVIRONMENT: 'Demo' },
    url: `${baseURL}/`,
    reuseExistingServer: false,
    timeout: 120_000,
  },
});
