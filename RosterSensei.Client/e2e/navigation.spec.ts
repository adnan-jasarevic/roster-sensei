import { test, expect } from './support/fixtures';

test.describe('main navigation', () => {
    test('Stratbook is greyed out and says it is coming soon', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');
        const item = page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'Stratbook' });
        const tooltip = page.getByRole('tooltip', { name: 'Coming soon' });

        await expect(item).toHaveAttribute('aria-disabled', 'true');
        await expect(item).toHaveAccessibleDescription('Coming soon');
        await expect(tooltip).toBeHidden();

        await item.hover();
        await expect(tooltip).toBeVisible();
        // Forced, as Playwright won't click something disabled by itself.
        await item.click({ force: true });
        await expect(page).toHaveURL(/\/dashboard$/);

        await page.getByRole('heading', { level: 1 }).click();
        await expect(tooltip).toBeHidden();
        await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Map Pool' }).focus();
        await page.keyboard.press('Tab');
        await expect(item).toBeFocused();
        await expect(tooltip).toBeVisible();
    });
});
