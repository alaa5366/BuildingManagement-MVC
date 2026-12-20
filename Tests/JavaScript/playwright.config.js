const { defineConfig } = require("@playwright/test");

// Browser smoke tests run against a live application:
//   E2E_SMOKE=1 E2E_BASE_URL=https://localhost:8443 E2E_PHONE=... E2E_PIN=... npx playwright test
// Optionally provide an authenticated session instead of credentials:
//   E2E_STORAGE_STATE=auth.json (create it with npx playwright codegen --save-storage=auth.json)
module.exports = defineConfig({
  testDir: "./e2e",
  timeout: 45000,
  expect: { timeout: 15000 },
  retries: 0,
  workers: 1,
  reporter: [["list"]],
  use: {
    baseURL: process.env.E2E_BASE_URL || "http://localhost:8080",
    storageState: process.env.E2E_STORAGE_STATE || undefined,
    ignoreHTTPSErrors: true,
    trace: "retain-on-failure",
    screenshot: "only-on-failure"
  }
});
