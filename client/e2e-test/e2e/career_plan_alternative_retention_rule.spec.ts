import { test, expect } from '@playwright/test';
import { loginAs, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD } from './helpers/auth';

test.describe('Career Plan Alternative 84% Retention Rule E2E Tests', () => {
  test.describe.configure({ mode: 'serial' });

  const timestamp = Date.now();
  const rand = () => (Math.random().toString(36).replace(/[^a-z]/g, '') + 'abcdef').substring(0, 6);

  // User 1: Alef -> Beth PASS via alternative (4M gross >= 100%, 3.4M 2-paid >= 84% [3.36M], 100% retention >= 79%)
  const userEmailPass = `career_alt_pass_${timestamp}@test.com`;
  const userNamePass = `Consultor Alt Pass ${rand()}`;

  // User 2: Alef -> Beth FAIL (< 84% 2-paid: 4M gross, 3.3M 2-paid < 3.36M)
  const userEmailFail84 = `career_alt_fail84_${timestamp}@test.com`;
  const userNameFail84 = `Consultor Alt FailRet ${rand()}`;

  // User 3: Alef -> Beth FAIL (< 100% gross: 3.9M gross < 4M, 3.4M 2-paid >= 3.36M)
  const userEmailFailGross = `career_alt_failgross_${timestamp}@test.com`;
  const userNameFailGross = `Consultor Alt FailGross ${rand()}`;

  const testPassword = 'string';

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post('/api/users/login', {
      data: { email: SUPERADMIN_EMAIL, password: SUPERADMIN_PASSWORD },
    });
    expect(loginRes.ok()).toBeTruthy();
    const superadminToken = (await loginRes.json()).data.token;
    const authHeaders = { Authorization: `Bearer ${superadminToken}` };

    const meRes = await request.get('/api/users/me', { headers: authHeaders });
    expect(meRes.ok()).toBeTruthy();
    const superadminId = (await meRes.json()).data.id;

    const levelsRes = await request.get('/api/classifications/levels', { headers: authHeaders });
    expect(levelsRes.ok()).toBeTruthy();
    const levels = (await levelsRes.json()).data || [];
    const alefLevel = levels.find((l: any) => l.name.toLowerCase() === 'alef');
    expect(alefLevel).toBeDefined();

    const registerAndAssign = async (name: string, email: string, levelId: number) => {
      const regRes = await request.post('/api/users/register', {
        headers: authHeaders,
        data: {
          name,
          email,
          password: testPassword,
          role: 'user',
          parentUserId: superadminId,
        },
      });
      if (!regRes.ok()) {
        console.error(`Register failed for ${email} (${regRes.status()}): ${await regRes.text()}`);
      }
      expect(regRes.ok()).toBeTruthy();
      await new Promise(r => setTimeout(r, 250));

      const usersRes = await request.get('/api/users?pageSize=1000', { headers: authHeaders });
      expect(usersRes.ok()).toBeTruthy();
      const allUsers = (await usersRes.json()).data?.items || [];
      const user = allUsers.find((u: any) => u.email.toLowerCase() === email.toLowerCase());
      expect(user).toBeDefined();

      const assignRes = await request.post('/api/classifications/assign', {
        headers: authHeaders,
        data: {
          userId: user.id,
          levelId,
          startDate: '2025-01-01T00:00:00Z',
        },
      });
      expect(assignRes.ok()).toBeTruthy();
      return user.id;
    };

    const createContract = async (contractNumber: string, totalAmount: number, status: string, contractDate: string, userId: string) => {
      const contractRes = await request.post('/api/contracts', {
        headers: authHeaders,
        data: {
          contractNumber,
          totalAmount,
          status,
          contractStartDate: contractDate,
          userId,
        },
      });
      expect(contractRes.ok()).toBeTruthy();
    };

    const now = new Date();
    // Reference month matches CareerReferenceDate.Resolve(now, 15)
    const refMonthOffset = now.getUTCDate() >= 15 ? 0 : -1;
    // Current reference month (paidMonths = 1 < 2 -> in Production 12m, excluded from CommercializedContracts minAge 2)
    const dateRefMonth = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + refMonthOffset, 10)).toISOString().split('T')[0];
    // 4 months before reference month (paidMonths >= 5 -> in Production 12m, CommercializedContracts, and StrictRetention 15m)
    const date4m = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + refMonthOffset - 4, 10)).toISOString().split('T')[0];

    // 1. Pass via alternative 84% rule
    const u1 = await registerAndAssign(userNamePass, userEmailPass, alefLevel.id);
    await createContract(`ALT-P-OLD-${timestamp}`, 3400000, 'Active', date4m, u1);
    await createContract(`ALT-P-NEW-${timestamp}`, 600000, 'Active', dateRefMonth, u1);

    // 2. Fail (< 84% 2-paid)
    const u2 = await registerAndAssign(userNameFail84, userEmailFail84, alefLevel.id);
    await createContract(`ALT-F84-OLD-${timestamp}`, 3300000, 'Active', date4m, u2);
    await createContract(`ALT-F84-NEW-${timestamp}`, 700000, 'Active', dateRefMonth, u2);

    // 3. Fail (< 100% gross production)
    const u3 = await registerAndAssign(userNameFailGross, userEmailFailGross, alefLevel.id);
    await createContract(`ALT-FG-OLD-${timestamp}`, 3400000, 'Active', date4m, u3);
    await createContract(`ALT-FG-NEW-${timestamp}`, 500000, 'Active', dateRefMonth, u3);
  });

  const selectUserInCareerPlan = async (page: any, email: string, name: string) => {
    await page.goto('/#/career-plan');
    await expect(page.getByRole('heading', { name: 'Plano de Carreira' })).toBeVisible({ timeout: 15000 });

    const userSelectInput = page.getByRole('textbox', { name: 'Selecione um Usuário' });
    await expect(userSelectInput).toBeVisible({ timeout: 15000 });
    await expect(userSelectInput).toBeEnabled({ timeout: 15000 });
    await userSelectInput.click();
    await userSelectInput.fill(email);

    const option = page.locator('.mantine-Select-option', { hasText: name });
    await expect(option).toBeVisible({ timeout: 10000 });
    await option.click();
  };

  test('qualifies via 84% retention alternative when 2-paid is 85% and gross production is 100%', async ({ page }) => {
    test.setTimeout(60000);

    await loginAs(page, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD);
    await selectUserInCareerPlan(page, userEmailPass, userNamePass);

    // Overall qualification badge should show Qualificado
    await expect(page.getByTestId('career-plan-qualified-badge')).toHaveText('Qualificado', { timeout: 15000 });

    // Primary 100% commercialized contracts row is not met (R$ 3.4M < R$ 4M)
    const mainRow = page.locator('table tbody tr', { hasText: /Contratos comercializados/i });
    await expect(mainRow).toBeVisible({ timeout: 15000 });
    await expect(mainRow).toContainText('R$ 3.400.000,00');
    await expect(mainRow.getByText('Não atingido')).toBeVisible();

    // Alternative gross production row is met (R$ 4M >= R$ 4M)
    const grossRow = page.locator('table tbody tr', { hasText: /Produção Anual \(12 meses\)/i });
    await expect(grossRow).toBeVisible();
    await expect(grossRow).toContainText('OU (Alt. 84%)');
    await expect(grossRow).toContainText('R$ 4.000.000,00');
    await expect(grossRow.getByText('Atingido')).toBeVisible();

    // Alternative 84% 2-paid retention row is met (R$ 3.4M >= R$ 3.36M)
    const alt84Row = page.locator('table tbody tr', { hasText: /Retenção 2 meses/i });
    await expect(alt84Row).toBeVisible();
    await expect(alt84Row).toContainText('OU (Alt. 84%)');
    await expect(alt84Row).toContainText('R$ 3.400.000,00');
    await expect(alt84Row).toContainText('R$ 3.360.000,00');
    await expect(alt84Row.getByText('Atingido')).toBeVisible();

    // Strict retention is met (100% >= 79%)
    const retRow = page.locator('table tbody tr', { hasText: 'Retenção Estrita (15 meses)' });
    await expect(retRow).toBeVisible();
    await expect(retRow.getByText('Atingido')).toBeVisible();
  });

  test('does not qualify when 2-paid is below 84% even with 100% gross production', async ({ page }) => {
    test.setTimeout(60000);

    await loginAs(page, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD);
    await selectUserInCareerPlan(page, userEmailFail84, userNameFail84);

    await expect(page.getByTestId('career-plan-qualified-badge')).toHaveText('Em progresso', { timeout: 15000 });

    const grossRow = page.locator('table tbody tr', { hasText: /Produção Anual \(12 meses\)/i });
    await expect(grossRow.getByText('Atingido')).toBeVisible();

    const alt84Row = page.locator('table tbody tr', { hasText: /Retenção 2 meses/i });
    await expect(alt84Row).toContainText('R$ 3.300.000,00');
    await expect(alt84Row.getByText('Não atingido')).toBeVisible();
  });

  test('does not qualify when gross production is below 100% even with 2-paid >= 84%', async ({ page }) => {
    test.setTimeout(60000);

    await loginAs(page, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD);
    await selectUserInCareerPlan(page, userEmailFailGross, userNameFailGross);

    await expect(page.getByTestId('career-plan-qualified-badge')).toHaveText('Em progresso', { timeout: 15000 });

    const grossRow = page.locator('table tbody tr', { hasText: /Produção Anual \(12 meses\)/i });
    await expect(grossRow).toContainText('R$ 3.900.000,00');
    await expect(grossRow.getByText('Não atingido')).toBeVisible();

    const alt84Row = page.locator('table tbody tr', { hasText: /Retenção 2 meses/i });
    await expect(alt84Row.getByText('Atingido')).toBeVisible();
  });

  test('consultants list shows 84% Ret. badge and includes alternative-qualified user in production-met filter', async ({ page }) => {
    test.setTimeout(60000);

    await loginAs(page, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD);
    await page.goto('/#/career-plan/consultants');
    await expect(page.getByRole('heading', { name: 'Performance do Consultor' })).toBeVisible({ timeout: 15000 });

    // Recalculate snapshots so new users appear
    const recalcBtn = page.getByRole('button', { name: 'Recalcular agora' });
    await recalcBtn.click();
    await expect(page.getByText(/Recálculo concluído com sucesso!/)).toBeVisible({ timeout: 20000 });

    // Filter by userNamePass
    const searchInput = page.getByPlaceholder('Nome ou e-mail...');
    await searchInput.fill(userNamePass);

    const row = page.locator('table tbody tr', { hasText: userNamePass });
    await expect(row).toBeVisible({ timeout: 10000 });
    await expect(row.getByText('84% Ret.')).toBeVisible();
    await expect(row.getByText('85%')).toBeVisible();

    // Check "Meta de produção atingida (≥ 100%)" — alternative-qualified user must still appear!
    const prodCheck = page.getByLabel('Meta de produção atingida (≥ 100%)');
    await prodCheck.check();
    await expect(row).toBeVisible();
  });
});
