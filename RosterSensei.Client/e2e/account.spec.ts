import { test, expect } from './support/fixtures';
import { member, team } from './support/mock-api';

const STEAM_ID = '76561198012345678';
const PROFILE_URL = `https://steamcommunity.com/profiles/${STEAM_ID}`;
const AVATAR = 'https://avatars.steamstatic.com/abc_medium.jpg';

test.describe('account page', () => {
    test('shows the Steam account the user signs in with', async ({ page, api }) => {
        api.steamProfile = { personaName: 'kenji-awp', avatarUrl: AVATAR };
        await page.route(AVATAR, route => route.fulfill({ status: 404 }));
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByText('kenji-awp')).toBeVisible();
        await expect(page.getByText('Verified', { exact: true })).toBeVisible();
        await expect(page.getByText(`SteamID64 ${STEAM_ID}`)).toBeVisible();
        await expect(page.getByRole('link', { name: /Steam profile/ })).toHaveAttribute('href', PROFILE_URL);
        // A verified link can't be swapped or removed here, and a Steam-only account has no password to change.
        await expect(page.getByRole('button', { name: /Unlink|Link Steam|Verify with Steam/ })).toHaveCount(0);
        await expect(page.getByRole('heading', { name: 'Password' })).toHaveCount(0);
    });

    test('an old pasted Steam ID shows as unverified', async ({ page, api }) => {
        api.steamId = '76561198000000099';
        api.steamVerified = false;
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByText('Unverified', { exact: true })).toBeVisible();
    });

    test('changes the display name', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        const name = page.getByLabel('Name', { exact: true });
        await expect(name).toHaveValue('sensei');
        await expect(page.getByRole('button', { name: 'Save name' })).toBeDisabled();

        await name.fill('  Sensei Prime  ');
        await page.getByRole('button', { name: 'Save name' }).click();

        await expect(page.getByText('Name changed.')).toBeVisible();
        await expect(name).toHaveValue('Sensei Prime');
        await expect(page.getByRole('button', { name: 'Save name' })).toBeDisabled();
        expect(api.requestsTo('PUT', /^\/Account\/display-name$/).map(r => r.body)).toEqual([{ displayName: 'Sensei Prime' }]);
    });

    test('a name someone else uses shows an error and keeps what was typed', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        const name = page.getByLabel('Name', { exact: true });
        await name.fill('taken');
        await page.getByRole('button', { name: 'Save name' }).click();

        await expect(page.getByRole('alert')).toHaveText('Someone else already uses this name. Try another one.');
        await expect(name).toHaveValue('taken');
        expect(api.displayName).toBe('sensei');
    });

    test('a name that is too short cannot be saved', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await page.getByLabel('Name', { exact: true }).fill('ab');
        await expect(page.getByRole('button', { name: 'Save name' })).toBeDisabled();
    });

    test('a failed load can be retried', async ({ page, api }) => {
        const restore = api.fail('GET', /^\/Account$/);
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByText("Couldn't load your account")).toBeVisible();
        restore();
        await page.getByRole('button', { name: 'Try again' }).click();
        await expect(page.getByLabel('Name', { exact: true })).toHaveValue('sensei');
    });

    test('the roster shows Steam names, avatars and unverified links', async ({ page, api }) => {
        await page.route(AVATAR, route => route.fulfill({ status: 404 }));
        api.teams = [team(1, 'Tokyo Ronin', 'Captain', true, {
            members: [
                member('me', 'Captain', { username: 'sensei', isOwner: true }),
                member('kenji', 'Player', {
                    steamId: STEAM_ID, steamProfileUrl: PROFILE_URL, steamVerified: true,
                    steamPersonaName: 'kenji-awp', steamAvatarUrl: AVATAR,
                }),
                member('yuki', 'Player', { steamId: '76561198000000099', steamProfileUrl: 'https://steamcommunity.com/profiles/76561198000000099', steamVerified: false }),
                member('mika', 'Officer'),
            ],
        })];
        await api.install(page);
        await page.goto('/team');

        const link = page.getByRole('link', { name: /profile of kenji/ });
        await expect(link).toHaveAttribute('href', PROFILE_URL);
        await expect(link).toHaveAttribute('target', '_blank');
        await expect(link).toContainText('kenji-awp');
        await expect(page.getByRole('link', { name: /profile of yuki, unverified/ })).toContainText('Steam');
        await expect(page.getByRole('link', { name: /profile of mika/ })).toHaveCount(0);
    });

    test('the account page is reachable from the navigation', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/dashboard');
        await page.getByRole('link', { name: 'Account' }).first().click();
        await expect(page.getByRole('heading', { name: 'Account', level: 1 })).toBeVisible();
    });
});
