import { test, expect } from './support/fixtures';

const PASSWORD = 'correct horse battery';

test.describe('signing up with a password', () => {
    test('makes the account, signs in and opens the dashboard', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByRole('link', { name: 'sign up with a password' }).click();
        await expect(page).toHaveURL(/\/register$/);
        await expect(page.getByText("A forgotten password can't be reset yet.")).toBeVisible();

        await page.getByLabel('Name', { exact: true }).fill('  Kenji  ');
        await page.getByLabel(/^Email/).fill('kenji@example.com');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByLabel('Confirm password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Create account' }).click();

        await expect(page).toHaveURL(/\/dashboard$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('test-token');
        expect(api.requestsTo('POST', /^\/Auth\/register$/).map(r => r.body)).toEqual([{ username: 'Kenji', email: 'kenji@example.com', password: PASSWORD }]);
    });

    test('the email is optional', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/register');

        await page.getByLabel('Name', { exact: true }).fill('Kenji');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByLabel('Confirm password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Create account' }).click();

        await expect(page).toHaveURL(/\/dashboard$/);
        expect(api.requestsTo('POST', /^\/Auth\/register$/).map(r => (r.body as { email: unknown }).email)).toEqual([null]);
    });

    test('a short or mismatched password is caught before anything is sent', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/register');

        await page.getByLabel('Name', { exact: true }).fill('Kenji');
        await page.getByLabel('Password', { exact: true }).fill('short');
        await page.getByRole('button', { name: 'Create account' }).click();
        await expect(page.getByText('The password must be at least 10 characters long.')).toBeVisible();

        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByLabel('Confirm password', { exact: true }).fill('something else');
        await page.getByRole('button', { name: 'Create account' }).click();
        await expect(page.getByText("The passwords don't match.")).toBeVisible();

        expect(api.requestsTo('POST', /^\/Auth\/register$/)).toHaveLength(0);
    });

    test('a taken name shows the server message', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/register');

        await page.getByLabel('Name', { exact: true }).fill('taken');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByLabel('Confirm password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Create account' }).click();

        await expect(page.getByRole('alert')).toHaveText('Someone else already uses this name. Try another one.');
        await expect(page).toHaveURL(/\/register$/);
    });

    test('an invite opened while signed out ends on the join page after signing up', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/join/some-token');
        await expect(page).toHaveURL(/\/login$/);

        await page.getByRole('link', { name: 'sign up with a password' }).click();
        await page.getByLabel('Name', { exact: true }).fill('Kenji');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByLabel('Confirm password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Create account' }).click();

        await expect(page).toHaveURL(/\/join\/some-token$/);
    });
});

test.describe('signing in with a password', () => {
    test('with the name or email', async ({ page, api }) => {
        api.hasPassword = true;
        api.email = 'sensei@example.com';
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Name or email').fill(' sensei@example.com ');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Sign in with password' }).click();

        await expect(page).toHaveURL(/\/dashboard$/);
        expect(api.requestsTo('POST', /^\/Auth\/login$/).map(r => r.body)).toEqual([{ login: 'sensei@example.com', password: PASSWORD }]);
    });

    test('a wrong password says so, says resets are not possible yet, and does not try to refresh', async ({ page, api }) => {
        api.hasPassword = true;
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await expect(page.getByText("Passwords can't be reset yet.", { exact: false })).toBeVisible();
        await page.getByLabel('Name or email').fill('sensei');
        await page.getByLabel('Password', { exact: true }).fill('not the password');
        await page.getByRole('button', { name: 'Sign in with password' }).click();

        await expect(page.getByRole('alert')).toHaveText('Wrong name, email or password.');
        await expect(page).toHaveURL(/\/login$/);
        expect(api.requestsTo('POST', /^\/Auth\/refresh$/)).toHaveLength(0);
    });

    test('a locked account says how long to wait', async ({ page, api }) => {
        api.on('POST', /^\/Auth\/login$/, () => ({
            status: 429,
            json: { title: 'Too many requests.', status: 429, detail: 'Too many wrong passwords, so this account is locked for now. Try again in 15 minutes.' },
        }));
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByLabel('Name or email').fill('sensei');
        await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
        await page.getByRole('button', { name: 'Sign in with password' }).click();

        await expect(page.getByText('Too many wrong passwords, so this account is locked for now. Try again in 15 minutes.')).toBeVisible();
    });
});

test.describe('an account without Steam', () => {
    test.beforeEach(({ api }) => {
        api.steamId = null;
        api.hasPassword = true;
        api.email = 'sensei@example.com';
    });

    test('links Steam from the Account page', async ({ page, api }) => {
        api.steamSignInAs = '76561198099999999';
        api.steamProfile = { personaName: 'kenji-awp', avatarUrl: null };
        const steamOpened = await api.fakeSteam(page);
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByText('No Steam account linked.')).toBeVisible();
        await expect(page.getByText("A forgotten password can't be reset yet.")).toBeVisible();
        await page.getByRole('button', { name: 'Link Steam account' }).click();

        await expect(page.getByText('Steam account linked.')).toBeVisible();
        await expect(page.getByText('kenji-awp')).toBeVisible();
        await expect(page.getByText('SteamID64 76561198099999999')).toBeVisible();
        await expect(page).toHaveURL(/\/account$/);
        await expect(page.getByRole('button', { name: 'Link Steam account' })).toHaveCount(0);
        // With Steam linked as a way back in, the warning about lost passwords goes away.
        await expect(page.getByText("A forgotten password can't be reset yet.")).toHaveCount(0);
        expect(steamOpened).toHaveLength(1);
        expect(api.requestsTo('POST', /^\/Auth\/steam\/link$/).map(r => r.body)).toEqual([{ returnUrl: new URL('/account', page.url()).toString() }]);
        expect(api.requestsTo('POST', /^\/Auth\/steam\/link\/complete$/)).toHaveLength(1);
    });

    test('a Steam account that has its own account shows why it cannot be linked', async ({ page, api }) => {
        api.on('POST', /^\/Auth\/steam\/link\/complete$/, () => ({
            status: 409,
            json: { message: 'This Steam account already has its own Roster Sensei account.' },
        }));
        await api.fakeSteam(page);
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Link Steam account' }).click();

        await expect(page.getByRole('alert')).toHaveText('This Steam account already has its own Roster Sensei account.');
        await expect(page.getByRole('button', { name: 'Link Steam account' })).toBeVisible();
    });

    test('changes the password and keeps this device signed in', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByText('sensei@example.com')).toBeVisible();
        await page.getByLabel('Current password').fill(PASSWORD);
        await page.getByLabel('New password', { exact: true }).fill('a brand new passphrase');
        await page.getByLabel('Confirm new password').fill('a brand new passphrase');
        await page.getByRole('button', { name: 'Change password' }).click();

        await expect(page.getByText('Password changed. Other devices are signed out.')).toBeVisible();
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('new-password-token');
        await expect(page.getByLabel('Current password')).toHaveValue('');
    });

    test('a wrong current password says so and stays signed in', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await page.getByLabel('Current password').fill('not the password');
        await page.getByLabel('New password', { exact: true }).fill('a brand new passphrase');
        await page.getByLabel('Confirm new password').fill('a brand new passphrase');
        await page.getByRole('button', { name: 'Change password' }).click();

        await expect(page.getByRole('alert')).toHaveText('Your current password is wrong.');
        await expect(page).toHaveURL(/\/account$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBe('test-token');
    });
});
