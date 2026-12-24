import { test, expect, addMatchByHand, chooseOption } from './support/fixtures';
import type { MockApi } from './support/mock-api';
import type { Page } from '@playwright/test';

/** "yyyy-MM-ddT20:30" a few days from now, for a datetime-local field. */
function inDays(days: number) {
    const date = new Date(Date.now() + days * 24 * 60 * 60 * 1000);
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T20:30`;
}

/** Opens the login page and starts guest mode. Returns how many API requests there were before. */
async function enterGuestMode(page: Page, api: MockApi) {
    await api.install(page, { signedIn: false });
    await page.goto('/login');
    // The page checks that the server is awake when it opens; that happens before guest mode.
    await expect.poll(() => api.requestsTo('GET', /^\/health/).length).toBe(1);
    const before = api.requests.length;
    await page.getByRole('button', { name: 'Try it without signing in' }).click();
    await expect(page).toHaveURL(/\/dashboard$/);
    return before;
}

test.describe('guest mode', () => {
    test('a guest gets a sample team and a tour, keeps changes until a reload, and never calls the API', async ({ page, api }) => {
        const before = await enterGuestMode(page, api);

        // The tour starts by itself and walks through the main pages.
        const tour = page.getByRole('dialog', { name: 'Guided tour' });
        await expect(tour.getByRole('heading', { name: 'Welcome to Roster Sensei' })).toBeVisible();
        await expect(tour.getByText('Step 1 of 9', { exact: true })).toBeVisible();
        await expect(tour.getByRole('button', { name: 'Next' })).toBeFocused();

        await tour.getByRole('button', { name: 'Next' }).click();
        await expect(page).toHaveURL(/\/team$/);
        await expect(tour.getByRole('heading', { name: 'Your roster' })).toBeVisible();

        // The arrow keys move too, and Back returns to the step's page.
        await page.keyboard.press('ArrowRight');
        await expect(page).toHaveURL(/\/matches$/);
        await expect(tour.getByRole('heading', { name: 'Matches' })).toBeVisible();
        await tour.getByRole('button', { name: 'Back' }).click();
        await expect(page).toHaveURL(/\/team$/);
        await expect(tour.getByRole('heading', { name: 'Your roster' })).toBeVisible();

        for (const [title, path] of [['Matches', '/matches'], ['Calendar', '/calendar'], ['Availability', '/availability'], ['Statistics', '/statistics'], ['Map pool', '/map-pool'], ['Stratbook', '/stratbook']]) {
            await tour.getByRole('button', { name: 'Next' }).click();
            await expect(page).toHaveURL(new RegExp(`${path}$`));
            await expect(tour.getByRole('heading', { name: title })).toBeVisible();
        }
        await tour.getByRole('button', { name: 'Next' }).click();
        await expect(tour.getByRole('heading', { name: 'Make it yours' })).toBeVisible();
        await tour.getByRole('button', { name: 'Finish' }).click();
        await expect(tour).toBeHidden();

        const banner = page.getByRole('region', { name: 'Guest mode' });
        await expect(banner).toContainText("You're trying Roster Sensei as a guest.");

        // The sample team has players and matches to show.
        await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Team' }).click();
        await expect(page).toHaveURL(/\/team$/);
        await expect(page.getByRole('table', { name: 'Members of Kitsune Five' }).getByRole('row').filter({ hasText: 'kenji' })).toBeVisible();

        // Something that needs a real account says so instead of failing.
        await page.getByRole('button', { name: 'Invite player' }).click();
        const invite = page.getByRole('dialog', { name: 'Invite a player' });
        await invite.getByRole('button', { name: 'Make invite link' }).click();
        await expect(invite.getByRole('alert')).toHaveText('Inviting players needs an account. Sign up to use it.');
        await invite.getByRole('button', { name: 'Cancel' }).click();

        // A change stays for as long as the tab is open.
        await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Matches' }).click();
        await expect(page.getByText('vs Blue Lantern').first()).toBeVisible();
        const dialog = await addMatchByHand(page, 'upcoming');
        await dialog.getByLabel('Opponent').fill('Sapporo Snow');
        await dialog.getByLabel('Date and time').fill(inDays(3));
        await dialog.getByRole('button', { name: 'Dust2' }).click();
        await dialog.getByRole('button', { name: 'Add match' }).click();
        await expect(dialog).toBeHidden();
        await expect(page.getByText('vs Sapporo Snow', { exact: true })).toBeVisible();

        // The new match added its opponent, and two of the sample ones can be merged.
        await page.getByRole('navigation', { name: 'Matches and opponents' }).getByRole('link', { name: 'Opponents' }).click();
        await expect(page.getByRole('link', { name: /^Sapporo Snow.*Not played yet/ })).toBeVisible();
        await page.getByRole('link', { name: /^Northwind/ }).click();
        await expect(page.getByRole('heading', { name: 'Northwind', level: 1 })).toBeVisible();
        await expect(page.getByText('2 wins, 0 losses')).toBeVisible();
        await page.getByRole('button', { name: 'Merge' }).click();
        const merge = page.getByRole('dialog', { name: 'Merge Northwind' });
        await chooseOption(page, merge.getByRole('combobox', { name: 'Same team as' }), 'Blue Lantern');
        await merge.getByRole('button', { name: 'Merge' }).click();
        await expect(page.getByRole('heading', { name: 'Blue Lantern', level: 1 })).toBeVisible();
        await expect(page.getByText('4 wins, 0 losses')).toBeVisible();

        await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Dashboard' }).click();
        await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
        await expect(page.getByText('vs Sapporo Snow', { exact: true })).toBeVisible();

        // Not one request went to the API since guest mode started.
        expect(api.requests.slice(before)).toEqual([]);

        // A reload ends guest mode: back to signing in, and the change is gone.
        await page.reload();
        await expect(page).toHaveURL(/\/login$/);
        await expect(page.getByRole('button', { name: 'Try it without signing in' })).toBeVisible();
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();

        await page.getByRole('button', { name: 'Try it without signing in' }).click();
        await page.getByRole('dialog', { name: 'Guided tour' }).getByRole('button', { name: 'Skip tour' }).click();
        await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Matches' }).click();
        await expect(page.getByText('vs Blue Lantern').first()).toBeVisible();
        await expect(page.getByText('vs Sapporo Snow', { exact: true })).toHaveCount(0);
    });

    test('Esc skips the tour, it can be taken again, and Exit leaves guest mode', async ({ page, api }) => {
        const before = await enterGuestMode(page, api);

        const tour = page.getByRole('dialog', { name: 'Guided tour' });
        await expect(tour.getByRole('heading', { name: 'Welcome to Roster Sensei' })).toBeVisible();
        await page.keyboard.press('Escape');
        await expect(tour).toBeHidden();

        const banner = page.getByRole('region', { name: 'Guest mode' });
        await banner.getByRole('button', { name: 'Tour' }).click();
        await expect(tour.getByRole('heading', { name: 'Welcome to Roster Sensei' })).toBeVisible();
        await tour.getByRole('button', { name: 'Skip tour' }).click();
        await expect(tour).toBeHidden();

        await banner.getByRole('button', { name: 'Exit' }).click();
        await expect(page).toHaveURL(/\/login$/);
        expect(api.requests.slice(before)).toEqual([]);

        // Signed out again: the app's pages send back to the login page.
        await page.goto('/dashboard');
        await expect(page).toHaveURL(/\/login$/);
    });

    test('Sign up leaves guest mode for the sign-up page', async ({ page, api }) => {
        await enterGuestMode(page, api);
        await page.getByRole('dialog', { name: 'Guided tour' }).getByRole('button', { name: 'Skip tour' }).click();

        await page.getByRole('region', { name: 'Guest mode' }).getByRole('button', { name: 'Sign up' }).click();

        await expect(page).toHaveURL(/\/register$/);
        await expect(page.getByRole('region', { name: 'Guest mode' })).toHaveCount(0);
    });

    test('the tour works on a phone', async ({ page, api }) => {
        await page.setViewportSize({ width: 375, height: 740 });
        await enterGuestMode(page, api);

        const tour = page.getByRole('dialog', { name: 'Guided tour' });
        await tour.getByRole('button', { name: 'Next' }).click();
        await expect(tour.getByRole('heading', { name: 'Your roster' })).toBeVisible();
        await tour.getByRole('button', { name: 'Next' }).click();
        await tour.getByRole('button', { name: 'Next' }).click();
        await expect(page).toHaveURL(/\/calendar$/);

        // The card stays inside the screen.
        const card = tour.getByRole('group', { name: 'Calendar' });
        const box = await card.boundingBox();
        expect(box).not.toBeNull();
        expect(box!.x).toBeGreaterThanOrEqual(0);
        expect(box!.x + box!.width).toBeLessThanOrEqual(375);
        expect(box!.y).toBeGreaterThanOrEqual(0);
        expect(box!.y + box!.height).toBeLessThanOrEqual(740);
    });
});
