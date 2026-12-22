import { defineConfig, devices } from '@playwright/test';
import { API_ORIGIN, CLIENT_ORIGIN, CLOSED_API_ORIGIN } from './support/env.mjs';

const ci = !!process.env['CI'];

export default defineConfig({
  testDir: './tests',
  outputDir: './test-results',
  fullyParallel: false,
  workers: 1,
  retries: ci ? 1 : 0,
  forbidOnly: ci,
  timeout: 30_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['html', { open: 'never', outputFolder: './playwright-report' }]],
  use: {
    baseURL: CLIENT_ORIGIN,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    serviceWorkers: 'block',
    trace: 'on-first-retry',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'setup',
      testMatch: /.*\.setup\.ts/,
      use: { ...devices['Desktop Chrome'], locale: 'pt-BR' },
    },
    {
      name: 'chromium',
      testIgnore: /.*\.setup\.ts/,
      dependencies: ['setup'],
      use: { ...devices['Desktop Chrome'], locale: 'pt-BR' },
    },
  ],
  webServer: [
    {
      command: 'node support/start-api.mjs',
      url: `${API_ORIGIN}/health/ready`,
      gracefulShutdown: { signal: 'SIGTERM', timeout: 10_000 },
      reuseExistingServer: !ci,
      timeout: 180_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
    {
      command: 'node support/start-api.mjs --registration-closed',
      url: `${CLOSED_API_ORIGIN}/health/ready`,
      gracefulShutdown: { signal: 'SIGTERM', timeout: 10_000 },
      reuseExistingServer: !ci,
      timeout: 180_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
    {
      command: 'node support/static-server.mjs',
      url: `${CLIENT_ORIGIN}/`,
      reuseExistingServer: !ci,
      timeout: 30_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
  ],
});
