import { test, expect } from './support/fixtures';
import type { MockApi } from './support/mock-api';

test.describe('logging in', () => {
    test('a correct password stores the token and opens the dashboard', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Email').fill('sensei@example.com');
        await page.getByLabel('Password', { exact: true }).fill('correct-horse');
        await page.getByRole('button', { name: 'Log in' }).click();

        await expect(page).toHaveURL(/\/dashboard$/);
        await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('test-token');
        expect(api.requestsTo('POST', /^\/Auth\/login$/)[0].body).toEqual({ email: 'sensei@example.com', password: 'correct-horse' });
    });

    test('a wrong password shows an error and stays on the login page', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Email').fill('sensei@example.com');
        await page.getByLabel('Password', { exact: true }).fill('wrong');
        await page.getByRole('button', { name: 'Log in' }).click();

        await expect(page.getByText('Invalid email or password')).toBeVisible();
        await expect(page).toHaveURL(/\/login$/);
    });

    test('too many attempts say how long to wait', async ({ page, api }) => {
        api.on('POST', /^\/Auth\/login$/, () => ({
            status: 429,
            json: { title: 'Too many requests.', status: 429, detail: 'Too many wrong passwords, so this account is locked for now. Try again in 15 minutes.' },
        }));
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Email').fill('sensei@example.com');
        await page.getByLabel('Password', { exact: true }).fill('correct-horse');
        await page.getByRole('button', { name: 'Log in' }).click();

        await expect(page.getByText('Too many wrong passwords, so this account is locked for now. Try again in 15 minutes.')).toBeVisible();
        await expect(page).toHaveURL(/\/login$/);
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

        await page.goto('/register');
        await expect(page.getByRole('heading', { name: 'Create your account' })).toBeVisible();
        await page.goto('/login');
        await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeVisible();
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
        // The teams and the invites load side by side; both are turned away before the refresh is back.
        await expect.poll(() => rejected.length).toBeGreaterThanOrEqual(2);
        refresh.release();

        await expect(page.getByText('No matches played yet')).toBeVisible();
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(1);
        expect(api.requestsTo('GET', /^\/Teams\/my-invites$/).length).toBeGreaterThanOrEqual(2);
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

    test('a wrong password is not mistaken for an expired session', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Email').fill('sensei@example.com');
        await page.getByLabel('Password', { exact: true }).fill('wrong');
        await page.getByRole('button', { name: 'Log in' }).click();

        await expect(page.getByText('Invalid email or password')).toBeVisible();
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(0);
    });
});
