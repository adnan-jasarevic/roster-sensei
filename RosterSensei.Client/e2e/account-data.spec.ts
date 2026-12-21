import { test, expect } from './support/fixtures';

test.describe('Your data', () => {
    test('downloads the data as a JSON file', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        const download = page.waitForEvent('download');
        await page.getByRole('button', { name: 'Download my data' }).click();

        expect((await download).suggestedFilename()).toMatch(/^roster-sensei-data-\d{4}-\d{2}-\d{2}\.json$/);
        expect(api.requestsTo('GET', /^\/account\/data$/)).toHaveLength(1);
    });

    test('deleting needs DELETE typed in, then signs out', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Delete my account' }).click();
        const dialog = page.getByRole('dialog', { name: 'Delete my account' });
        await expect(dialog.getByText(/Deleted player/)).toBeVisible();
        const confirm = dialog.getByRole('button', { name: 'Delete my account' });
        await expect(confirm).toBeDisabled();

        await dialog.getByRole('textbox').fill('DELETE');
        await confirm.click();

        await expect(page).toHaveURL(/\/login$/);
        expect(api.requestsTo('DELETE', /^\/account$/)).toHaveLength(1);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
    });

    test('an Owner sees why the account cannot be deleted yet', async ({ page, api }) => {
        api.fail('DELETE', /^\/account$/, 400, 'You own Tokyo Ronin. Transfer ownership to an Officer or a Coach or delete the team first.');
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Delete my account' }).click();
        const dialog = page.getByRole('dialog', { name: 'Delete my account' });
        await dialog.getByRole('textbox').fill('DELETE');
        await dialog.getByRole('button', { name: 'Delete my account' }).click();

        await expect(dialog.getByRole('alert')).toContainText('You own Tokyo Ronin');
        await expect(page).toHaveURL(/\/account$/);
    });
});

test.describe('Signed-in devices', () => {
    test('signing out everywhere asks first, then ends the session here too', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Sign out everywhere' }).click();
        const dialog = page.getByRole('dialog', { name: 'Sign out everywhere' });
        await expect(dialog.getByText(/every device/)).toBeVisible();
        await dialog.getByRole('button', { name: 'Sign out everywhere' }).click();

        await expect(page).toHaveURL(/\/login$/);
        expect(api.requestsTo('POST', /^\/Auth\/logout-everywhere$/)).toHaveLength(1);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).toBeNull();
    });

    test('stays signed in when it fails', async ({ page, api }) => {
        api.fail('POST', /^\/Auth\/logout-everywhere$/, 500, 'Something went wrong processing your request. Please try again.');
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Sign out everywhere' }).click();
        const dialog = page.getByRole('dialog', { name: 'Sign out everywhere' });
        await dialog.getByRole('button', { name: 'Sign out everywhere' }).click();

        await expect(dialog.getByRole('alert')).toBeVisible();
        await expect(page).toHaveURL(/\/account$/);
        expect(await page.evaluate(() => localStorage.getItem('jwt_token'))).not.toBeNull();
    });
});

test.describe('Privacy page', () => {
    test('is open without signing in and linked from the sign-in page', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');

        await page.getByRole('link', { name: 'Privacy' }).click();

        await expect(page.getByRole('heading', { level: 1, name: 'Privacy' })).toBeVisible();
        await expect(page.getByRole('link', { name: 'tauzendgtaw@gmail.com' }).first()).toHaveAttribute('href', 'mailto:tauzendgtaw@gmail.com');
        await expect(page.getByRole('link', { name: 'Back to sign in' })).toBeVisible();
    });
});
