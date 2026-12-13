import { test, expect } from '@playwright/test';
import { loginAs, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD } from './helpers/auth';

const settle = (ms = 300) => new Promise((r) => setTimeout(r, ms));

test.describe('[TEAR 4] Late Contracts Checklist', () => {
  test.describe.configure({ mode: 'serial' });

  const RUN_LETTERS = Array.from({ length: 8 }, () =>
    String.fromCharCode(97 + Math.floor(Math.random() * 26))
  ).join('');
  const RUN_ID = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  const gestor = {
    name: `Gestor LC ${RUN_LETTERS}`,
    email: `gestor.lc.${RUN_ID}@test.com`,
    password: 'Password123!',
    role: 'admin',
  };
  const sellerA = {
    name: `Vendedor A ${RUN_LETTERS}`,
    email: `sellera.lc.${RUN_ID}@test.com`,
    password: 'Password123!',
    role: 'user',
  };
  const sellerB = {
    name: `Vendedor B ${RUN_LETTERS}`,
    email: `sellerb.lc.${RUN_ID}@test.com`,
    password: 'Password123!',
    role: 'user',
  };
  const outsider = {
    name: `Outsider LC ${RUN_LETTERS}`,
    email: `outsider.lc.${RUN_ID}@test.com`,
    password: 'Password123!',
    role: 'user',
  };

  const contractA = `LCA${RUN_ID}`;
  const contractB = `LCB${RUN_ID}`;
  const contractOut = `LCOUT${RUN_ID}`;

  let superadminToken: string;
  let sellerAId: string;
  let contractAId: number;

  async function registerUser(request: any, user: { name: string; email: string; password: string; role: string }, parentUserId: string): Promise<string> {
    const res = await request.post('/api/users/register', {
      headers: { Authorization: `Bearer ${superadminToken}` },
      data: { ...user, parentUserId },
    });
    expect(res.ok(), `Failed to register ${user.email}: ${await res.text()}`).toBeTruthy();
    return (await res.json()).data.id;
  }

  async function createContract(request: any, contractNumber: string, userId: string, status: string, customerName: string): Promise<number> {
    const res = await request.post('/api/contracts', {
      headers: { Authorization: `Bearer ${superadminToken}` },
      data: {
        contractNumber,
        userId,
        totalAmount: 1500,
        status,
        contractStartDate: new Date().toISOString(),
        customerName,
      },
    });
    expect(res.ok(), `Failed to create contract ${contractNumber}: ${await res.text()}`).toBeTruthy();
    return (await res.json()).data.id;
  }

  async function enableLateChecklistFlag(request: any) {
    const listRes = await request.get('/api/feature-flags/admin', {
      headers: { Authorization: `Bearer ${superadminToken}` },
    });
    expect(listRes.ok()).toBeTruthy();
    const flags = (await listRes.json()).data || [];
    const existing = flags.find((f: any) => f.key === 'late_checklist');
    if (!existing) {
      const createRes = await request.post('/api/feature-flags/admin', {
        headers: { Authorization: `Bearer ${superadminToken}` },
        data: { key: 'late_checklist', name: 'Checklist de Atrasados', isEnabled: true },
      });
      expect(createRes.ok()).toBeTruthy();
    } else if (!existing.isEnabled) {
      const updateRes = await request.put(`/api/feature-flags/admin/${existing.id}`, {
        headers: { Authorization: `Bearer ${superadminToken}` },
        data: { name: existing.name, description: existing.description, isEnabled: true },
      });
      expect(updateRes.ok()).toBeTruthy();
    }
  }

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post('/api/users/login', {
      data: { email: SUPERADMIN_EMAIL, password: SUPERADMIN_PASSWORD },
    });
    expect(loginRes.ok()).toBeTruthy();
    superadminToken = (await loginRes.json()).data.token;

    const meRes = await request.get('/api/users/me', {
      headers: { Authorization: `Bearer ${superadminToken}` },
    });
    const superadminId = (await meRes.json()).data.id;

    await enableLateChecklistFlag(request);

    const gestorId = await registerUser(request, gestor, superadminId);
    await settle();

    sellerAId = await registerUser(request, sellerA, gestorId);
    const sellerBId = await registerUser(request, sellerB, gestorId);
    const outsiderId = await registerUser(request, outsider, superadminId);
    await settle();

    contractAId = await createContract(request, contractA, sellerAId, 'Late1', `Cliente A ${RUN_LETTERS}`);
    await createContract(request, contractB, sellerBId, 'Late2', `Cliente B ${RUN_LETTERS}`);
    await createContract(request, contractOut, outsiderId, 'Late3', `Cliente Out ${RUN_LETTERS}`);
  });

  test('Gestor sees Ferramentas menu, tabs (Lista de Itens / Resumo), Portuguese status, and assigns responsibles', async ({ page }) => {
    await loginAs(page, gestor.email, gestor.password);
    await page.getByTestId('nav-ferramentas').click();

    await expect(page).toHaveURL(/#\/late-checklist/);
    await expect(page.getByRole('heading', { name: 'Checklist de Atrasados' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('tab', { name: 'Lista de Itens' })).toBeVisible();
    await expect(page.getByRole('tab', { name: 'Resumo' })).toBeVisible();

    const table = page.getByTestId('late-items');
    await expect(table.getByText(contractA)).toBeVisible({ timeout: 15000 });
    await expect(table.getByText(contractB)).toBeVisible();
    await expect(table.getByText(contractOut)).not.toBeVisible();
    await expect(table.locator('tr', { hasText: contractA })).toContainText('Atrasado 1');
    await expect(table.locator('tr', { hasText: contractB })).toContainText('Atrasado 2');

    // Assign sellerA as responsible on contractB
    const rowB = table.locator('tr', { hasText: contractB });
    await rowB.getByRole('button', { name: 'Responsáveis' }).click();

    const modal = page.getByRole('dialog');
    await expect(modal.getByText(`Responsáveis — contrato ${contractB}`)).toBeVisible();
    await modal.getByRole('textbox', { name: 'Responsáveis pelo checklist' }).click();
    await page.getByRole('option', { name: sellerA.name }).click();
    await modal.getByText(`Responsáveis — contrato ${contractB}`).click();
    await modal.getByRole('button', { name: 'Salvar' }).click();

    await expect(rowB).toContainText(sellerA.name, { timeout: 10000 });

    // Switch to Resumo tab
    await page.getByRole('tab', { name: 'Resumo' }).click();
    await expect(page.getByTestId('late-stats')).toBeVisible({ timeout: 10000 });
  });

  test('Consultant clicks contract number to see last-year history and records contact attempts', async ({ page }) => {
    await loginAs(page, sellerA.email, sellerA.password);
    await page.goto('/#/late-checklist');

    await expect(page.getByRole('heading', { name: 'Checklist de Atrasados' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('tab', { name: 'Resumo' })).not.toBeVisible();

    const table = page.getByTestId('late-items');
    await expect(table.getByText(contractA)).toBeVisible({ timeout: 15000 });
    await expect(table.getByText(contractB)).toBeVisible();
    await expect(table.getByText(contractOut)).not.toBeVisible();

    // Open contacts modal by clicking the contract number
    const rowA = table.locator('tr', { hasText: contractA });
    await rowA.getByRole('button', { name: contractA }).click();

    const modal = page.getByRole('dialog');
    await expect(modal.getByText(`Contatos — contrato ${contractA}`)).toBeVisible();
    await expect(modal.getByTestId('contract-detail-summary')).toContainText('Atrasou 1 vez no último ano');

    // Attempt 1: Não responde via WhatsApp
    await modal.getByRole('textbox', { name: 'Resultado' }).click();
    await page.getByRole('option', { name: 'Não responde' }).click();
    await modal.getByRole('textbox', { name: 'Observação' }).fill('Sem resposta 1');
    await modal.getByRole('button', { name: 'Registrar contato' }).click();

    await expect(modal.getByText('Sem resposta 1')).toBeVisible({ timeout: 10000 });
    await expect(modal.getByText(sellerA.name).first()).toBeVisible();

    // Attempt 2: Contato efetuado via Chamada
    await modal.getByRole('textbox', { name: 'Resultado' }).click();
    await page.getByRole('option', { name: 'Contato efetuado' }).click();
    await modal.getByRole('textbox', { name: 'Canal' }).click();
    await page.getByRole('option', { name: 'Chamada' }).click();
    await modal.getByRole('textbox', { name: 'Observação' }).fill('Cliente atendeu');
    await modal.getByRole('button', { name: 'Registrar contato' }).click();

    await expect(modal.getByText('Cliente atendeu')).toBeVisible({ timeout: 10000 });
    await modal.locator('button.mantine-Modal-close').click();

    await expect(rowA).toContainText('Contato efetuado', { timeout: 10000 });
    await expect(rowA).toContainText('2 tentativa(s)');
  });

  test('Recovering contract to Active closes checklist item as Recuperado', async ({ page, request }) => {
    const updateRes = await request.put(`/api/contracts/${contractAId}`, {
      headers: { Authorization: `Bearer ${superadminToken}` },
      data: { status: 'Active', userId: sellerAId },
    });
    expect(updateRes.ok(), `Failed to recover contract: ${await updateRes.text()}`).toBeTruthy();

    await loginAs(page, gestor.email, gestor.password);
    await page.goto('/#/late-checklist');

    const table = page.getByTestId('late-items');
    await expect(table.getByText(contractB)).toBeVisible({ timeout: 15000 });
    await expect(table.getByText(contractA)).not.toBeVisible();

    // Filter Ciclo = Recuperados
    await page.getByRole('textbox', { name: 'Ciclo' }).click();
    await page.getByRole('option', { name: 'Recuperados' }).click();

    const rowA = table.locator('tr', { hasText: contractA });
    await expect(rowA).toBeVisible({ timeout: 15000 });
    await expect(rowA).toContainText('Recuperado');
  });
});
