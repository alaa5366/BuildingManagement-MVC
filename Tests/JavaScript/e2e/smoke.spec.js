const { test, expect } = require("@playwright/test");

// Browser-level smoke tests. They need a running application with a seeded database,
// so they only run when E2E_SMOKE=1 is set. See playwright.config.js.
const enabled = process.env.E2E_SMOKE === "1";
const hasSession = Boolean(process.env.E2E_STORAGE_STATE);

test.describe("browser smoke", () => {
  test.skip(!enabled, "Set E2E_SMOKE=1 and E2E_BASE_URL to run browser smoke tests.");

  test("sign-in page renders without a server error", async ({ page }) => {
    const response = await page.goto("/Account/LoginChoice");
    expect(response && response.status()).toBeLessThan(500);
    await expect(page.locator("body")).toBeVisible();
    await expect(page.locator("form, a[href*='Login'], a[href*='UnifiedLogin']").first()).toBeVisible();
  });

  test("month filter does not submit on click and submits on change", async ({ page }) => {
    test.skip(!hasSession, "Set E2E_STORAGE_STATE to an authenticated session file.");

    const filterPath = process.env.E2E_FILTER_PATH || "/Expenses";
    await page.goto(filterPath);
    const month = page.locator('input[type="month"][data-action="submitForm"]').first();
    await expect(month).toBeVisible();

    const urlBefore = page.url();
    await month.click();
    await expect(page).toHaveURL(urlBefore);

    await month.fill("2026-01");
    await page.waitForURL(/month=2026-01/);
    await expect(page.locator('input[type="month"][data-action="submitForm"]').first()).toBeVisible();
  });
});
