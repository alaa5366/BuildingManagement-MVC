const { test, expect } = require("@playwright/test");
const AxeBuilder = require("@axe-core/playwright").default;

// Browser-level smoke tests. They need a running application with a seeded database,
// so they only run when E2E_SMOKE=1 is set. See playwright.config.js.
const enabled = process.env.E2E_SMOKE === "1";
const hasSession = Boolean(process.env.E2E_STORAGE_STATE);
const phone = process.env.E2E_PHONE;
const pin = process.env.E2E_PIN;
const canSignIn = hasSession || (phone && pin);

// Collects Content-Security-Policy violations reported to the console.
function watchCspViolations(page) {
  const violations = [];
  page.on("console", (message) => {
    if (message.type() === "error" && /Content Security Policy/i.test(message.text()))
      violations.push(message.text());
  });
  return violations;
}

async function signIn(page) {
  if (hasSession) return;
  await page.goto("/Account/UnifiedLogin");
  await page.fill('input[name="Identifier"]', phone);
  await page.fill('input[name="Credential"]', pin);
  await page.locator('input[name="Credential"]').press("Enter");
  await page.waitForLoadState("networkidle");

  // A multi-context account first chooses its workspace.
  if (page.url().includes("SelectRoleContext")) {
    await page.locator("form[action*='SelectRoleContext'] button").first().click();
    await page.waitForLoadState("networkidle");
  }
}

test.describe("browser smoke", () => {
  test.skip(!enabled, "Set E2E_SMOKE=1 and E2E_BASE_URL to run browser smoke tests.");

  test("sign-in page renders without a server error or CSP violation", async ({ page }) => {
    const cspViolations = watchCspViolations(page);
    const response = await page.goto("/Account/UnifiedLogin");
    expect(response && response.status()).toBeLessThan(500);
    await expect(page.locator('input[name="Identifier"]')).toBeVisible();
    await expect(page.locator('input[name="Credential"]')).toBeVisible();
    expect(cspViolations, cspViolations.join("\n")).toEqual([]);

    const axe = await new AxeBuilder({ page }).analyze();
    const blocking = axe.violations.filter(
      (violation) => violation.impact === "critical" || violation.impact === "serious"
    );
    expect(
      blocking.map((violation) => violation.id + ": " + violation.help),
      JSON.stringify(blocking, null, 2)
    ).toEqual([]);
  });

  test("month filter does not submit on click and submits on change", async ({ page }) => {
    test.skip(!canSignIn, "Set E2E_PHONE/E2E_PIN or E2E_STORAGE_STATE.");
    const cspViolations = watchCspViolations(page);

    await signIn(page);
    await page.goto("/ResidentWallet");

    const filter = page.locator('select[name="allMonths"][data-action="submitForm"]').first();
    await expect(filter).toBeVisible();

    const urlBefore = page.url();
    await filter.dispatchEvent("click");
    await page.waitForTimeout(500);
    expect(page.url()).toBe(urlBefore);

    await filter.selectOption("true");
    await page.waitForURL(/allMonths=True/i);
    await expect(page.locator('select[name="allMonths"]').first()).toHaveValue("true");
    expect(cspViolations, cspViolations.join("\n")).toEqual([]);

    const axe = await new AxeBuilder({ page }).analyze();
    const blocking = axe.violations.filter(
      (violation) => violation.impact === "critical" || violation.impact === "serious"
    );
    expect(
      blocking.map((violation) => violation.id + ": " + violation.help),
      JSON.stringify(blocking, null, 2)
    ).toEqual([]);
  });
});
