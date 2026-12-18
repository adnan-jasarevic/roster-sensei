import { test, expect } from './support/fixtures';
import { adminStats } from './support/mock-api';

// The usage page only the admin can open. The API answers 404 to everyone else.
test.describe('Usage page', () => {
    test('sends everyone but the admin back to the dashboard', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/admin/stats');
        await expect(page).toHaveURL(/\/dashboard$/);
    });

    test('opens from the feedback form and shows the totals', async ({ page, api }) => {
        api.on('GET', /^\/feedback\/admin$/, () => ({ status: 204 }));
        api.on('GET', /^\/admin\/stats$/, () => ({ json: adminStats() }));
        await api.install(page);
        await page.goto('/dashboard');

        await page.getByRole('button', { name: 'Send feedback' }).click();
        await page.getByRole('dialog', { name: 'Send feedback' }).getByRole('link', { name: 'See usage' }).click();

        await expect(page.getByRole('heading', { level: 1, name: 'Usage' })).toBeVisible();
        const main = page.getByRole('main');
        await expect(main.getByRole('definition')).toHaveText(['128', '34', '9in 7 days, 17 in 30 days', '21248 in 30 days']);
        await expect(main.getByText('2 older accounts have no sign-up date')).toBeVisible();
    });

    test('shows sign-ups per day or per week', async ({ page, api }) => {
        api.on('GET', /^\/admin\/stats$/, () => ({ json: adminStats() }));
        await api.install(page);
        await page.goto('/admin/stats');

        const main = page.getByRole('main');
        await expect(main.getByText('31 sign-ups in the last 30 days.')).toBeVisible();
        const days = main.getByRole('figure', { name: 'Sign-ups in the last 30 days' });
        await expect(days.getByRole('listitem')).toHaveCount(8);
        await expect(days.getByRole('listitem').last()).toHaveText('Dec 18: 1 sign-up');

        await main.getByText('12 weeks', { exact: true }).click();
        const weeks = main.getByRole('figure', { name: 'Sign-ups in the last 12 weeks' });
        await expect(weeks.getByRole('listitem')).toHaveText(['Dec 5 to Dec 11: 4 sign-ups', 'Dec 12 to Dec 18: 27 sign-ups']);
    });

    test('says so when nobody signed up, and lets a failed load be retried', async ({ page, api }) => {
        const recover = api.fail('GET', /^\/admin\/stats$/, 500);
        await api.install(page);
        await page.goto('/admin/stats');
        await expect(page.getByRole('alert')).toContainText("That didn't load");

        recover();
        const stats = adminStats({ accountsWithoutDate: 0 });
        stats.signUps = stats.signUps.map(day => ({ ...day, count: 0 }));
        api.on('GET', /^\/admin\/stats$/, () => ({ json: stats }));
        await page.getByRole('button', { name: 'Try again' }).click();
        await expect(page.getByText('No sign-ups in the last 30 days', { exact: true })).toBeVisible();
    });
});
