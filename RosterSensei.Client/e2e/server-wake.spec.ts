import { test, expect } from './support/fixtures';

const WAKING = 'Waking up the server';

test.describe('server waking up', () => {
    test('a quick answer shows no waking screen', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible();
        await page.waitForTimeout(3000);
        await expect(page.getByText(WAKING)).toHaveCount(0);
        expect(api.requestsTo('GET', /^\/health$/)).toHaveLength(1);
    });

    test('a slow start shows the waking screen until the server answers', async ({ page, api }) => {
        const start = api.hold('GET', /^\/health$/);
        await api.install(page);
        await page.goto('/dashboard');
        await start.requested;

        await expect(page.getByRole('heading', { name: WAKING })).toBeVisible();
        await expect(page.getByRole('status').filter({ hasText: 'about a minute' })).toBeVisible();

        start.release();
        await expect(page.getByRole('heading', { name: WAKING })).toHaveCount(0);
        await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible();
    });

    test('keeps checking while the gateway says the server is not up yet', async ({ page, api }) => {
        const recover = api.fail('GET', /^\/health$/, 503);
        await api.install(page);
        await page.goto('/login');

        await expect(page.getByRole('heading', { name: WAKING })).toBeVisible();
        await expect.poll(() => api.requestsTo('GET', /^\/health$/).length).toBeGreaterThan(1);

        recover();
        await expect(page.getByRole('heading', { name: WAKING })).toHaveCount(0, { timeout: 10_000 });
    });

    test('Escape does not close the waking screen', async ({ page, api }) => {
        const start = api.hold('GET', /^\/health$/);
        await api.install(page);
        await page.goto('/dashboard');
        await expect(page.getByRole('heading', { name: WAKING })).toBeVisible();

        await page.keyboard.press('Escape');
        await expect(page.getByRole('heading', { name: WAKING })).toBeVisible();
        start.release();
    });

    test('a page load that hits a gateway error is sent again once the server is up', async ({ page, api }) => {
        let failed = false;
        api.on('GET', /^\/Teams\/1\/dashboard$/, () => {
            if (failed) return undefined;
            failed = true;
            return { status: 502 };
        });
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByText("Couldn't load this team")).toHaveCount(0);
        await expect.poll(() => api.requestsTo('GET', /^\/Teams\/1\/dashboard$/).length).toBe(2);
        await expect.poll(() => api.requestsTo('GET', /^\/health$/).length).toBeGreaterThan(1);
    });

});
