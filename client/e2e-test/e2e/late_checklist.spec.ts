import { test, expect } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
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
    const noResponseRadio = modal.getByRole('radio', { name: 'Não responde' });
    await noResponseRadio.check();
    await expect(noResponseRadio).toBeChecked();
    await modal.getByRole('radio', { name: 'WhatsApp' }).check();
    await modal.getByRole('textbox', { name: 'Observação' }).fill('Sem resposta 1');
    const registerBtn = modal.getByRole('button', { name: 'Registrar contato' });
    await expect(registerBtn).toBeEnabled();
    await registerBtn.click();

    await expect(modal.getByText('Sem resposta 1')).toBeVisible({ timeout: 10000 });
    await expect(modal.getByText(sellerA.name).first()).toBeVisible();

    // Attempt 2: Contato efetuado via Chamada
    const effectiveRadio = modal.getByRole('radio', { name: 'Contato efetuado' });
    await effectiveRadio.check();
    await expect(effectiveRadio).toBeChecked();
    await modal.getByRole('radio', { name: 'Chamada' }).check();
    await modal.getByRole('textbox', { name: 'Observação' }).fill('Cliente atendeu');
    await expect(registerBtn).toBeEnabled();
    await registerBtn.click();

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

    // Recovered contract leaves open list and counts as 1 Recuperado in Resumo tab
    await page.getByRole('tab', { name: 'Resumo' }).click();
    await expect(page.getByTestId('late-stats')).toContainText('1 (50%)', { timeout: 10000 });
  });

  test('Consultor import saves encrypted customer details and displays them in checklist modal', async ({ page }) => {
    const tempDir = path.join(__dirname, '../temp');
    if (!fs.existsSync(tempDir)) fs.mkdirSync(tempDir, { recursive: true });

    const ts = Date.now();
    const importedContract = `9988${String(ts).slice(-6)}`;
    const header = 'Identificador.Cota,Cod.Ponto de Venda,Ponto de Venda,Cod.Comissionado,Comissionado,Fim.Vigência,Data.Venda,Data.Cancelamento.Cota,Grupo,Cota,Versão,Nº Contrato,Definição.Situação,Num.Primeira Assembleia,Data Primeira Assembleia,CPF / CNPJ Cons.,Consorciado,Contemplação,Data Contemplação,Bem,Descrição,Valor Saldo Devedor,% Saldo Devedor,% FC Pago,R$ Bem Venda,R$ Bem Atual,Quant.Parcelas Pagas,Quant.Parcelas A Pagar,Num Proxima Assembleia,Data Proximo Vencimento,Valor da Parcela,Valor FC Mês,Valor FR Mês,Valor TA Mês,Valor do Crédito Contemplado,Valor do Crédito Corrigido,Valor do Bem Entregue,Valor do Bem a Pagar,Prazo da Cota,Últ.Pagto Parcela,Quant.Parcelas em Atraso,Valor Parcelas em Atraso,e-mail,ddd,Telefone,Endereço,NO_Endereco,Bairro,Complemento,CEP,Cidade,Estado,Estado.Civil,Idade.Cliente,Dt.Nascimento,Filtro de Cotas';
    const row = `ID1,PV100,Loja Sul,6111,Consultor Teste,,2026-01-10,,5001,100,1,${importedContract},Normal,1,2026-02-15,98765432100,Cliente Checklist Import,Nao,,Automovel,Carro,0,0,0,120000.00,120000.00,4,56,2,2026-12-20,1450.00,0,0,0,0,0,0,0,60,2026-11-20,1,1450.00,cliente.lc@test.com,11,988887777,Rua Um,100,Centro,,01000000,Campinas,SP,Solteiro,30,1996-01-01,1`;
    const csvPath = path.join(tempDir, `consultor_lc_${ts}.csv`);
    fs.writeFileSync(csvPath, `${header}\n${row}\n`, 'utf-8');

    await loginAs(page, SUPERADMIN_EMAIL, SUPERADMIN_PASSWORD);
    await page.goto('/#/contracts');
    await expect(page.getByRole('heading', { name: 'Gerenciamento de Contratos' })).toBeVisible({ timeout: 15000 });

    await page.click('button:has-text("Importar")');
    await expect(page.getByText('Importar Contratos em Lote')).toBeVisible({ timeout: 10000 });
    await page.setInputFiles('input#file', csvPath);

    const nextBtn = page.locator('button:has-text("Próximo")');
    await expect(nextBtn).toBeEnabled({ timeout: 10000 });
    await nextBtn.click();

    const proceedAnywayBtn = page.locator('button:has-text("Prosseguir Assim Mesmo")');
    if (await proceedAnywayBtn.isVisible({ timeout: 500 }).catch(() => false)) {
      await proceedAnywayBtn.click();
    }

    await expect(page.getByText('Mapeamento')).toBeVisible({ timeout: 15000 });
    const confirmBtn = page.locator('button:has-text("Confirmar e Importar")');
    await expect(confirmBtn).toBeEnabled({ timeout: 15000 });
    await confirmBtn.click();
    await expect(page.getByText(/Importados: 1/)).toBeVisible({ timeout: 30000 });
    await page.click('button:has-text("Fechar")');

    await page.goto('/#/late-checklist');
    await page.getByRole('textbox', { name: 'Vínculo de Usuário' }).click();
    await page.getByRole('option', { name: 'Todos' }).click();
    await page.getByRole('textbox', { name: 'Buscar' }).fill(importedContract);
    const table = page.getByTestId('late-items');
    const rowImported = table.locator('tr', { hasText: importedContract });
    await expect(rowImported).toBeVisible({ timeout: 15000 });

    await rowImported.getByRole('button', { name: importedContract }).click();
    const summary = page.getByRole('dialog').getByTestId('contract-detail-summary');
    await expect(summary).toContainText('Cliente Checklist Import');
    await expect(summary).toContainText('98765432100');
    await expect(summary).toContainText('(11) 988887777');
    await expect(summary).toContainText('cliente.lc@test.com');
    await expect(summary).toContainText('Campinas - SP');
    await expect(summary).toContainText('4');
  });
});
