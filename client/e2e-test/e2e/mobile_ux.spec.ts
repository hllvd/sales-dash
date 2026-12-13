import { test, expect } from '@playwright/test';

const MOBILE_VIEWPORT = { width: 375, height: 667 };

test.describe('Mobile UX & Responsiveness (375x667)', () => {
  test.beforeEach(async ({ page }) => {
    await page.setViewportSize(MOBILE_VIEWPORT);
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Meus Contratos' })).toBeVisible({ timeout: 15000 });
  });

  test('Meus Contratos renders collapsible filters without horizontal overflow', async ({ page }) => {
    // Collapsible filter toggle should be visible on mobile
    const filterToggle = page.getByTestId('mobile-filter-toggle');
    await expect(filterToggle).toBeVisible();
    await expect(filterToggle).toHaveAttribute('aria-expanded', 'false');

    // Expanding filters reveals date inputs
    await filterToggle.click();
    await expect(filterToggle).toHaveAttribute('aria-expanded', 'true');
    await expect(page.locator('#startDate')).toBeVisible();

    // No document-level horizontal overflow
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - window.innerWidth
    );
    expect(overflow).toBeLessThanOrEqual(2);
  });

  test('Mobile menu chevron expands submenu without closing drawer', async ({ page }) => {
    const header = page.locator('.mantine-AppShell-header');
    const sidebar = page.locator('.mantine-AppShell-navbar');

    await header.locator('button.mantine-Burger-root').click();
    await expect(sidebar).toBeVisible();

    // Expand Usuários submenu via its chevron button
    const usersChevron = sidebar.getByTestId('toggle-users-submenu');
    if (await usersChevron.isVisible()) {
      await usersChevron.click();
      // Drawer stays open and Árvore sublink is visible
      await expect(sidebar).toBeVisible();
      await expect(sidebar.getByRole('link', { name: 'Árvore' })).toBeVisible();
    }
  });

  test('Key consultant and management pages fit mobile viewport without horizontal overflow', async ({ page }) => {
    const routes = [
      '#/my-profile',
      '#/preferences',
      '#/reports',
      '#/views',
      '#/requests',
    ];

    for (const route of routes) {
      await page.goto(`/${route}`);
      await page.waitForTimeout(500);
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - window.innerWidth
      );
      expect(overflow, `Horizontal overflow detected on ${route}`).toBeLessThanOrEqual(4);
    }
  });
});
