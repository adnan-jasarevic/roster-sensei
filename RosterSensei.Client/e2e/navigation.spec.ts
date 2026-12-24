import { test, expect } from './support/fixtures';

test.describe('main navigation', () => {
    test('Stratbook opens from the sidebar', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');
        await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Stratbook' }).click();

        await expect(page).toHaveURL(/\/stratbook$/);
        await expect(page.getByRole('heading', { name: 'Stratbook', level: 1 })).toBeVisible();
    });
});
