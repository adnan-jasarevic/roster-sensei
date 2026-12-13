import { test, expect } from './support/fixtures';
import { team } from './support/mock-api';

const TOKEN = 'k3nj1-1nv1t3-l1nk-t0k3n-xxxxxxxxxxxxxxxxxxxx';

test.describe('invite links on the roster', () => {
    test('a manager makes a link, copies it, and can cancel it later', async ({ page, api, context }) => {
        await context.grantPermissions(['clipboard-read', 'clipboard-write']);
        await api.install(page);
        await page.goto('/team');
        await expect(page.getByRole('table', { name: 'Members of Tokyo Ronin' })).toBeVisible();
        await expect(page.getByRole('heading', { name: 'Unused invite links' })).toHaveCount(0);

        await page.getByRole('button', { name: 'Invite player' }).click();
        const dialog = page.getByRole('dialog', { name: 'Invite a player' });
        await dialog.getByRole('button', { name: 'Make invite link' }).click();

        const link = dialog.getByLabel('Invite link');
        await expect(link).toHaveValue(/\/join\/link-/);
        const url = await link.inputValue();
        expect(new URL(url).origin).toBe(new URL(page.url()).origin);
        await expect(dialog.getByText(/Expires in (2|3) days/)).toBeVisible();

        await dialog.getByRole('button', { name: 'Copy link' }).click();
        await expect(dialog.getByRole('button', { name: 'Copied' })).toBeVisible();
        expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(url);

        await dialog.getByRole('button', { name: 'Done' }).click();
        await expect(dialog).toBeHidden();

        // The link shows in the list without the link itself, which only its maker ever saw.
        await expect(page.getByRole('heading', { name: 'Unused invite links' })).toBeVisible();
        await expect(page.getByText('Link by sensei')).toBeVisible();
        await expect(page.getByText(url)).toHaveCount(0);

        await page.getByRole('button', { name: /Cancel the link sensei made/ }).click();
        await expect(page.getByText('Invite link canceled.')).toBeVisible();
        await expect(page.getByRole('heading', { name: 'Unused invite links' })).toHaveCount(0);
        expect(api.requestsTo('DELETE', /^\/Teams\/1\/invites\/\d+$/)).toHaveLength(1);
    });

    test('the dialog starts over each time it opens', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/team');

        await page.getByRole('button', { name: 'Invite player' }).click();
        const dialog = page.getByRole('dialog', { name: 'Invite a player' });
        await dialog.getByRole('button', { name: 'Make invite link' }).click();
        await expect(dialog.getByLabel('Invite link')).toBeVisible();
        await dialog.getByRole('button', { name: 'Make another link' }).click();
        await expect.poll(() => api.requestsTo('POST', /^\/Teams\/1\/invites$/).length).toBe(2);
        await dialog.getByRole('button', { name: 'Done' }).click();

        await page.getByRole('button', { name: 'Invite player' }).click();
        await expect(dialog.getByLabel('Invite link')).toHaveCount(0);
        await expect(dialog.getByRole('button', { name: 'Make invite link' })).toBeVisible();
    });

    test('a failed link shows the error in the dialog', async ({ page, api }) => {
        api.fail('POST', /^\/Teams\/1\/invites$/, 409, 'This team has 20 unused invite links. Cancel some before making more.');
        await api.install(page);
        await page.goto('/team');

        await page.getByRole('button', { name: 'Invite player' }).click();
        const dialog = page.getByRole('dialog', { name: 'Invite a player' });
        await dialog.getByRole('button', { name: 'Make invite link' }).click();
        await expect(dialog.getByRole('alert')).toHaveText('This team has 20 unused invite links. Cancel some before making more.');
        await expect(dialog.getByLabel('Invite link')).toHaveCount(0);
    });

    test('a link used in the meantime shows an error and leaves the list', async ({ page, api }) => {
        api.teamInvites[1] = [{
            inviteId: 5, senderUsername: 'mika',
            createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 3_600_000 * 5).toISOString(),
        }];
        api.on('DELETE', /^\/Teams\/1\/invites\/5$/, () => {
            api.teamInvites[1] = [];
            return { status: 404, json: { message: 'This invite link was already used or canceled.' } };
        });
        await api.install(page);
        await page.goto('/team');

        await expect(page.getByText('Expires in 4 hours')).toBeVisible();
        await page.getByRole('button', { name: /Cancel the link mika made/ }).click();
        await expect(page.getByText('This invite link was already used or canceled.')).toBeVisible();
        await expect(page.getByText('Link by mika')).toHaveCount(0);
    });

    test('Players never ask for the team invites', async ({ page, api }) => {
        api.teams = [team(1, 'Tokyo Ronin', 'Player', false)];
        await api.install(page);
        await page.goto('/team');
        await expect(page.getByRole('table', { name: 'Members of Tokyo Ronin' })).toBeVisible();

        await expect(page.getByRole('button', { name: 'Invite player' })).toHaveCount(0);
        await expect(page.getByRole('heading', { name: 'Unused invite links' })).toHaveCount(0);
        expect(api.requestsTo('GET', /^\/Teams\/1\/invites$/)).toHaveLength(0);
    });
});

test.describe('joining through an invite link', () => {
    function kyotoLink(api: import('./support/mock-api').MockApi) {
        api.joinLinks[TOKEN] = {
            teamId: 9, teamName: 'Kyoto Kitsune', senderUsername: 'kitsune',
            expiresAt: new Date(Date.now() + 3_600_000 * 30).toISOString(), alreadyMember: false,
            team: team(9, 'Kyoto Kitsune', 'Player', false),
        };
    }

    test('shows the team and joins it as a Player', async ({ page, api }) => {
        kyotoLink(api);
        await api.install(page);
        await page.goto(`/join/${TOKEN}`);

        await expect(page.getByRole('heading', { name: 'Kyoto Kitsune' })).toBeVisible();
        await expect(page.getByText('Invited by kitsune')).toBeVisible();
        await page.getByRole('button', { name: 'Join Kyoto Kitsune' }).click();

        await expect(page).toHaveURL(/\/team$/);
        await expect(page.getByText('You joined Kyoto Kitsune.')).toBeVisible();
        await expect(page.getByRole('table', { name: 'Members of Kyoto Kitsune' })).toBeVisible();
        expect(api.requestsTo('POST', /^\/Teams\/join\//)).toHaveLength(1);
    });

    test('a signed-out visitor signs in with Steam and comes back to the link', async ({ page, api }) => {
        kyotoLink(api);
        await api.install(page, { signedIn: false });
        await api.fakeSteam(page);
        await page.goto(`/join/${TOKEN}`);

        await expect(page).toHaveURL(/\/login$/);
        await page.getByRole('button', { name: 'Sign in with Steam' }).click();

        await expect(page).toHaveURL(new RegExp(`/join/${TOKEN}$`));
        await expect(page.getByRole('button', { name: 'Join Kyoto Kitsune' })).toBeVisible();
    });

    test('a used or expired link says so', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/join/not-a-real-link');

        await expect(page.getByText("This invite link doesn't work")).toBeVisible();
        await expect(page.getByRole('link', { name: 'Go to the dashboard' })).toBeVisible();
    });

    test('a member of the team just gets a way to open it', async ({ page, api }) => {
        kyotoLink(api);
        api.teams.push(team(9, 'Kyoto Kitsune', 'Player', false));
        await api.install(page);
        await page.goto(`/join/${TOKEN}`);

        await expect(page.getByText("You're already on this team.")).toBeVisible();
        await expect(page.getByRole('button', { name: 'Join Kyoto Kitsune' })).toHaveCount(0);
        await page.getByRole('button', { name: 'Open the team' }).click();
        await expect(page.getByRole('table', { name: 'Members of Kyoto Kitsune' })).toBeVisible();
        expect(api.requestsTo('POST', /^\/Teams\/join\//)).toHaveLength(0);
    });
});
