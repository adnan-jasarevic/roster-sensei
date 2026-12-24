import AxeBuilder from '@axe-core/playwright';
import type { Page } from '@playwright/test';
import { test, expect, focused, hasHorizontalScroll } from './support/fixtures';
import type { MockApi } from './support/mock-api';

const STATISTICS_FILE = /\/assets\/statistics-[^/]*\.js$/;

const crashScreen = (page: Page) => page.getByRole('alert').filter({ has: page.getByRole('heading', { name: 'Something went wrong', level: 1 }) });
const menuLink = (page: Page, name: string) => page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name });
const pickMap = (page: Page, name: string) => page.locator('label').filter({ hasText: new RegExp(`^${name}\\d*$`) }).click();

/** An answer the dashboard can't draw, so it throws while rendering. Returns a function that ends it. */
function breakDashboard(api: MockApi) {
    let broken = true;
    api.on('GET', /^\/Teams\/1\/dashboard$/, () => (broken ? { json: { recentMatches: 'broken' } } : undefined));
    return () => { broken = false; };
}

/** Counts page loads, to tell a reload from a move inside the app. */
function countLoads(page: Page) {
    let loads = 0;
    page.on('request', request => { if (request.isNavigationRequest()) loads++; });
    return () => loads;
}

const scan = async (page: Page) => (await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    .analyze()).violations.map(v => `${v.id}: ${v.help} (${v.nodes.map(n => n.target.join(' ')).join(', ')})`);

test.describe('a page whose file fails to load', () => {
    test('reloads once by itself, then shows the crash screen with the menu', async ({ page, api }) => {
        await api.install(page);
        await page.route(STATISTICS_FILE, route => route.abort());
        await page.goto('/dashboard');
        const loads = countLoads(page);
        await menuLink(page, 'Statistics').click();

        await expect(crashScreen(page)).toBeVisible();
        expect(loads()).toBe(1);

        await menuLink(page, 'Matches').click();
        await expect(page.getByRole('heading', { name: 'Matches', level: 1 })).toBeVisible();
        await expect(crashScreen(page)).toHaveCount(0);
        expect(loads()).toBe(1);
    });

    test('the crash screen stays away while the page reloads by itself', async ({ page, api }) => {
        await api.install(page);
        // A page that's being reloaded can't be looked at from here, so it notes by itself what it showed.
        await page.addInitScript(() => {
            new MutationObserver(() => {
                const text = document.querySelector('main')?.textContent ?? '';
                if (text.includes('Something went wrong')) sessionStorage.setItem('e2e-saw-crash', '1');
            }).observe(document, { childList: true, subtree: true });
        });
        await page.goto('/dashboard');
        await page.route(STATISTICS_FILE, route => route.abort());
        const loads = countLoads(page);
        // The reload takes a while to answer, long enough for the page to show something. By then the file is back.
        await page.route('**/statistics', async route => {
            await new Promise(resolve => setTimeout(resolve, 800));
            await page.unroute(STATISTICS_FILE);
            await route.continue();
        });

        await menuLink(page, 'Statistics').click();
        await expect(page.getByRole('heading', { name: 'Statistics', level: 1 })).toBeVisible();
        expect(loads()).toBe(1);
        expect(await page.evaluate(() => sessionStorage.getItem('e2e-saw-crash'))).toBeNull();
    });

    test('Reload page brings it back once the file is there', async ({ page, api }) => {
        await api.install(page);
        await page.route(STATISTICS_FILE, route => route.abort());
        await page.goto('/statistics');
        await expect(crashScreen(page)).toBeVisible();

        await page.unroute(STATISTICS_FILE);
        await page.getByRole('button', { name: 'Reload page' }).click();
        await expect(page.getByRole('heading', { name: 'Statistics', level: 1 })).toBeVisible();
    });
});

test.describe('a page that breaks while rendering', () => {
    test('shows the crash screen, and other pages still work', async ({ page, api }) => {
        breakDashboard(api);
        await api.install(page);
        await page.goto('/dashboard');

        await expect(crashScreen(page)).toBeVisible();
        await expect(page).toHaveTitle('Something went wrong · Roster Sensei');
        await expect(focused(page)).toHaveText('Something went wrong');
        await page.keyboard.press('Tab');
        await expect(focused(page)).toHaveText('Reload page');

        await menuLink(page, 'Matches').click();
        await expect(page.getByRole('heading', { name: 'Matches', level: 1 })).toBeVisible();
        await expect(crashScreen(page)).toHaveCount(0);
    });

    test('opening the same page again from the menu tries it again', async ({ page, api }) => {
        const repair = breakDashboard(api);
        await api.install(page);
        await page.goto('/dashboard');
        await expect(crashScreen(page)).toBeVisible();
        const loads = countLoads(page);

        // Still broken: the crash screen comes back.
        await menuLink(page, 'Dashboard').click();
        await expect(crashScreen(page)).toBeVisible();

        repair();
        await menuLink(page, 'Dashboard').click();
        await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible();
        expect(loads()).toBe(0);
    });

    test('keeps stratbook text that is not saved yet', async ({ page, api }) => {
        breakDashboard(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pickMap(page, 'Mirage');
        await page.getByLabel('Entry, New strat').fill('First in');

        await menuLink(page, 'Dashboard').click();
        await expect(crashScreen(page)).toBeVisible();
        await menuLink(page, 'Stratbook').click();
        await pickMap(page, 'Mirage');
        await expect(page.getByLabel('Entry, New strat')).toHaveValue('First in');
    });
});

test('when the app around the pages breaks, a screen for the whole app shows, and Reload page recovers', async ({ page, api }) => {
    let broken = true;
    // Not a list, so the layout itself throws.
    api.on('GET', /^\/Teams\/my-teams$/, () => (broken ? { json: { teams: 'broken' } } : undefined));
    await api.install(page);
    await page.goto('/dashboard');

    await expect(crashScreen(page)).toBeVisible();
    await expect(page.getByRole('navigation')).toHaveCount(0);
    expect(await scan(page)).toEqual([]);

    broken = false;
    await page.getByRole('button', { name: 'Reload page' }).click();
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible();
});

for (const theme of ['dark', 'light'] as const) {
    test(`the crash screen passes the accessibility scan, ${theme} theme`, async ({ page, api }) => {
        breakDashboard(api);
        await page.addInitScript(t => localStorage.setItem('rs-theme', t), theme);
        await api.install(page);
        await page.goto('/dashboard');
        await expect(crashScreen(page)).toBeVisible();
        await page.waitForTimeout(400);

        expect(await scan(page)).toEqual([]);
    });
}

test('the crash screen fits a 320px phone', async ({ page, api }) => {
    await page.setViewportSize({ width: 320, height: 640 });
    breakDashboard(api);
    await api.install(page);
    await page.goto('/dashboard');
    await expect(crashScreen(page)).toBeVisible();

    expect(await hasHorizontalScroll(page)).toBe(false);
});
