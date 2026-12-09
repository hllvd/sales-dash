import { test, expect } from '@playwright/test';
import { loginAs } from './helpers/auth';

test.describe('[TEAR 4] Feature Flags Management & Enforcement', () => {
  test.describe.configure({ mode: 'serial' });

  const SA = { email: 'superadmin@salesapp.com', password: 'string' };
  const RUN_LETTERS = Array.from({ length: 8 }, () =>
    String.fromCharCode(97 + Math.floor(Math.random() * 26))
  ).join('');
  const RUN_ID = RUN_LETTERS + Date.now().toString().slice(-6);
  const testAdmin = {
    name: `FF Admin ${RUN_LETTERS}`,
    email: `ff.admin.${RUN_ID}@test.com`,
    password: 'Password123!',
    role: 'admin',
  };

  let superadminToken: string;

  async function upsertFlag(
    request: any,
    key: string,
    name: string,
    isEnabled: boolean
  ) {
    const listRes = await request.get('/api/feature-flags/admin', {
      headers: { Authorization: `Bearer ${superadminToken}` },
    });
    expect(listRes.ok()).toBeTruthy();
    const flags = (await listRes.json()).data || [];
    const existing = flags.find((f: any) => f.key === key);

    if (!existing) {
      const createRes = await request.post('/api/feature-flags/admin', {
        headers: { Authorization: `Bearer ${superadminToken}` },
        data: { key, name, isEnabled },
      });
      expect(createRes.ok()).toBeTruthy();
    } else {
      const updateRes = await request.put(`/api/feature-flags/admin/${existing.id}`, {
        headers: { Authorization: `Bearer ${superadminToken}` },
        data: { name: existing.name, description: existing.description, isEnabled },
      });
      expect(updateRes.ok()).toBeTruthy();
    }
  }

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post('/api/users/login', {
      data: { email: SA.email, password: SA.password },
    });
    expect(loginRes.ok()).toBeTruthy();
    superadminToken = (await loginRes.json()).data.token;

    const meRes = await request.get('/api/users/me', {
      headers: { Authorization: `Bearer ${superadminToken}` },
    });
    const superadminId = (await meRes.json()).data.id;

    // Register a regular admin user to verify non-SuperAdmin behavior
    const regRes = await request.post('/api/users/register', {
      headers: { Authorization: `Bearer ${superadminToken}` },
      data: {
        name: testAdmin.name,
        email: testAdmin.email,
        password: testAdmin.password,
        role: testAdmin.role,
        parentUserId: superadminId,
      },
    });
    expect(regRes.ok()).toBeTruthy();

    // Ensure both flags start disabled (false)
    await upsertFlag(request, 'import_wizard', 'Assistente de Importação', false);
    await upsertFlag(request, 'create_contract', 'Criar Contrato', false);
  });

  test('SuperAdmin bypasses disabled flags and sees Feature Flags admin page', async ({ page }) => {
    await loginAs(page, SA.email, SA.password);
    await page.goto('/#/admin-tools/feature-flags');

    await expect(page.getByRole('heading', { name: 'Feature Flags' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByText('import_wizard')).toBeVisible();
    await expect(page.getByText('create_contract')).toBeVisible();

    // SuperAdmin bypass: still sees Criar button in #/contracts even when create_contract is false
    await page.goto('/#/contracts');
    await expect(page.getByRole('heading', { name: 'Gerenciamento de Contratos' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('button', { name: 'Criar', exact: true })).toBeVisible();

    // SuperAdmin bypass: still accesses #/import-wizard even when import_wizard is false
    await page.goto('/#/import-wizard');
    await expect(page).toHaveURL(/#\/import-wizard/);
  });

  test('Regular user is blocked from import-wizard and Criar Contrato when flags are false', async ({ page }) => {
    await loginAs(page, testAdmin.email, testAdmin.password);

    // Direct navigation to #/import-wizard redirects to #/home
    await page.goto('/#/import-wizard');
    await expect(page).toHaveURL(/#\/home/, { timeout: 15000 });

    // In #/contracts, Criar button is hidden
    await page.goto('/#/contracts');
    await expect(page.getByRole('heading', { name: 'Gerenciamento de Contratos' })).toBeVisible({ timeout: 15000 });
    await expect(page.locator('.contracts-loading')).not.toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('button', { name: 'Criar', exact: true })).toHaveCount(0);
  });

  test('Toggling flags ON in Admin UI enables features for regular user', async ({ page }) => {
    await loginAs(page, SA.email, SA.password);
    await page.goto('/#/admin-tools/feature-flags');
    await expect(page.getByRole('heading', { name: 'Feature Flags' })).toBeVisible({ timeout: 15000 });

    // Toggle import_wizard ON via UI Switch
    const importSwitch = page.getByLabel('Alternar import_wizard');
    await page.locator('tr', { hasText: 'import_wizard' }).locator('.mantine-Switch-track').click();
    await expect(importSwitch).toBeChecked({ timeout: 10000 });

    // Toggle create_contract ON via UI Switch
    const contractSwitch = page.getByLabel('Alternar create_contract');
    await page.locator('tr', { hasText: 'create_contract' }).locator('.mantine-Switch-track').click();
    await expect(contractSwitch).toBeChecked({ timeout: 10000 });

    // Now regular user sees Criar button in #/contracts and can access #/import-wizard
    await loginAs(page, testAdmin.email, testAdmin.password);
    await page.goto('/#/contracts');
    await expect(page.getByRole('heading', { name: 'Gerenciamento de Contratos' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('button', { name: 'Criar', exact: true })).toBeVisible();

    await page.goto('/#/import-wizard');
    await expect(page).toHaveURL(/#\/import-wizard/, { timeout: 15000 });
  });
});
