import { test, expect } from './support/fixtures';
import type { MockApi } from './support/mock-api';

test.describe('signing in with Steam', () => {
    test('Steam confirms the sign-in, the token is stored and the dashboard opens', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        const steamOpened = await api.fakeSteam(page);
        await page.goto('/login');

        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page).toHaveURL(/\/dashboard$/);
        await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('test-token');
        // Steam was asked to come back to the login page, and the reply was sent once, even under StrictMode.
        expect(steamOpened).toHaveLength(1);
        expect(api.requestsTo('POST', /^\/Auth\/steam$/).map(r => r.body)).toEqual([{ returnUrl: new URL('/login', page.url()).toString() }]);
        const completes = api.requestsTo('POST', /^\/Auth\/steam\/complete$/);
        expect(completes).toHaveLength(1);
        expect((completes[0].body as { parameters: Record<string, string> }).parameters['openid.mode']).toBe('id_res');
    });

    test('cancelling at Steam says so and stays on the login page', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await api.fakeSteam(page, { cancel: true });
        await page.goto('/login');

        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page.getByRole('alert')).toHaveText('Steam sign-in was cancelled.');
        await expect(page).toHaveURL(/\/login$/);
        await expect(page.getByRole('button', { name: 'Sign in with Steam' })).toBeVisible();
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
    });

    test('a failed start shows the error and stays on the page', async ({ page, api }) => {
        api.fail('POST', /^\/Auth\/steam$/, 400, "Steam sign-in can't return to this site.");
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page.getByRole('alert')).toHaveText("Steam sign-in can't return to this site.");
        await expect(page).toHaveURL(/\/login$/);
    });

    test('too many sign-ins say how long to wait', async ({ page, api }) => {
        api.on('POST', /^\/Auth\/steam$/, () => ({
            status: 429,
            json: { title: 'Too many requests.', status: 429, detail: 'Too many sign-ins from this network. Try again in 10 minutes.' },
        }));
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page.getByText('Too many sign-ins from this network. Try again in 10 minutes.')).toBeVisible();
    });

    test('the old register page sends people to the sign-in page', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/register');

        await expect(page).toHaveURL(/\/login$/);
        await expect(page.getByRole('button', { name: 'Sign in with Steam' })).toBeVisible();
    });

    test('private pages send a signed-out user to the login page', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/team');

        await expect(page).toHaveURL(/\/login$/);
    });

    test('an expired token whose refresh is refused sends the user back to the login page', async ({ page, api }) => {
        api.on('GET', /^\/Teams\/my-teams$/, () => ({ status: 401 }));
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page).toHaveURL(/\/login$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(1);
    });

    test('logging out clears the token and ends the session on the server', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');
        await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();

        await page.getByRole('button', { name: 'Log out' }).first().click();

        await expect(page).toHaveURL(/\/login$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
        await expect.poll(() => api.requestsTo('POST', /^\/Auth\/logout$/).length).toBe(1);
    });

    for (const path of ['/', '/login', '/register']) {
        test(`a signed-in user who opens ${path} goes straight to the dashboard`, async ({ page, api }) => {
            await api.install(page);
            await page.goto(path);

            await expect(page).toHaveURL(/\/dashboard$/);
            await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
        });
    }

    test('after logging out, the login page stays put', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');
        await page.getByRole('button', { name: 'Log out' }).first().click();
        await expect(page).toHaveURL(/\/login$/);

        await page.goto('/login');
        await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
    });
});

test.describe('refreshing the session', () => {
    /** Every request with the old token gets 401, like an access token that has expired. */
    function expireOldToken(api: MockApi) {
        const rejected: string[] = [];
        for (const method of ['GET', 'POST', 'PUT', 'DELETE']) {
            api.on(method, /.*/, request => {
                if (request.headers()['authorization'] !== 'Bearer test-token') return undefined;
                rejected.push(new URL(request.url()).pathname);
                return { status: 401 };
            });
        }
        return rejected;
    }

    test('an expired token is refreshed and the request sent again', async ({ page, api }) => {
        api.refreshedToken = 'fresh-token';
        expireOldToken(api);
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByText('No matches played yet')).toBeVisible();
        await expect(page).toHaveURL(/\/dashboard$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('fresh-token');
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(1);
    });

    test('requests that fail together wait for one shared refresh', async ({ page, api }) => {
        api.refreshedToken = 'fresh-token';
        const rejected = expireOldToken(api);
        const refresh = api.hold('POST', /^\/Auth\/refresh$/);
        await api.install(page);
        await page.goto('/dashboard');

        await refresh.requested;
        // The teams and the bell load side by side; both are turned away before the refresh is back.
        await expect.poll(() => rejected.length).toBeGreaterThanOrEqual(2);
        refresh.release();

        await expect(page.getByText('No matches played yet')).toBeVisible();
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(1);
        expect(api.requestsTo('GET', /^\/notifications$/i).length).toBeGreaterThanOrEqual(2);
    });

    test('a request refused again after a refresh signs the user out', async ({ page, api }) => {
        api.refreshedToken = 'fresh-token';
        api.on('GET', /^\/Teams\/my-teams$/, () => ({ status: 401 }));
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page).toHaveURL(/\/login$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(1);
    });

    test('a refresh that cannot reach the server keeps the user signed in', async ({ page, api }) => {
        expireOldToken(api);
        api.fail('POST', /^\/Auth\/refresh$/, 503);
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByText("Couldn't load your teams")).toBeVisible();
        await expect(page).toHaveURL(/\/dashboard$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('test-token');
    });

    test('a failed Steam sign-in is not mistaken for an expired session', async ({ page, api }) => {
        api.fail('POST', /^\/Auth\/steam\/complete$/, 401, "Steam couldn't confirm this sign-in. Please try again.");
        await api.install(page, { signedIn: false });
        await api.fakeSteam(page);
        await page.goto('/login');

        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page.getByRole('alert')).toHaveText("Steam couldn't confirm this sign-in. Please try again.");
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(0);
    });
});

test('logging out while the session is being refreshed stays logged out', async ({ page, api }) => {
    api.refreshedToken = 'fresh-token';
    await api.install(page);
    await page.goto('/dashboard');
    await expect(page.getByText('No matches played yet')).toBeVisible();

    // The token runs out, and the next page has to refresh it.
    api.on('GET', /.*/, request => (request.headers()['authorization'] === 'Bearer test-token' ? { status: 401 } : undefined));
    const refresh = api.hold('POST', /^\/Auth\/refresh$/);
    await page.getByRole('link', { name: 'Matches', exact: true }).click();
    await refresh.requested;
    await page.getByRole('button', { name: 'Log out' }).click();
    await expect(page).toHaveURL(/\/login$/);

    const refreshed = page.waitForResponse(/\/Auth\/refresh$/);
    refresh.release();
    await (await refreshed).finished();
    await page.evaluate(() => new Promise(resolve => setTimeout(resolve, 0)));
    expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
});
