const { defineConfig } = require("@playwright/test");

// Browser smoke tests run against a live application:
//   E2E_SMOKE=1 E2E_BASE_URL=http://localhost:8080 E2E_STORAGE_STATE=auth.json npx playwright test
// The storage state is an authenticated session exported with:
//   npx playwright codegen --save-storage=auth.json <base URL>
module.exports = defineConfig({
  testDir: "./e2e",
  timeout: 30000,
  expect: { timeout: 10000 },
  retries: 0,
  workers: 1,
  reporter: [["list"]],
  use: {
    baseURL: process.env.E2E_BASE_URL || "http://localhost:8080",
    storageState: process.env.E2E_STORAGE_STATE || undefined,
    trace: "retain-on-failure",
    screenshot: "only-on-failure"
  }
});
