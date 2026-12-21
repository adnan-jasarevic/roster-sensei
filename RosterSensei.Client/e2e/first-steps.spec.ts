import { test, expect } from './support/fixtures';
import { ME, finishedMatch, member, team, teamEvent } from './support/mock-api';

// A team with only the person who made it, and nothing on the schedule.
const newTeam = (role: Parameters<typeof team>[2] = 'Captain', isOwner = true) =>
    team(1, 'Tokyo Ronin', role, isOwner, { members: [member(ME.id, role, { username: ME.username, isOwner })] });

test.describe('first steps for a new team', () => {
    test('a new team sees all three steps, and inviting reuses the invite dialog', async ({ page, api, context }) => {
        await context.grantPermissions(['clipboard-read', 'clipboard-write']);
        api.teams = [newTeam()];
        api.steamId = null;
        await api.install(page);
        await page.goto('/dashboard');

        const card = page.getByRole('region', { name: 'First steps' });
        await expect(card).toBeVisible();
        await expect(card.getByText('0 of 3 done.')).toBeVisible();
        await expect(card.getByText('Invite your players (to do)')).toBeVisible();
        await expect(card.getByText('Link your Steam account (to do)')).toBeVisible();
        await expect(card.getByText('Add your first match or event (to do)')).toBeVisible();
        await expect(card.getByRole('link', { name: 'Link Steam' })).toHaveAttribute('href', '/account');
        await expect(card.getByRole('link', { name: 'Open calendar' })).toHaveAttribute('href', '/calendar');

        await card.getByRole('button', { name: 'Invite players' }).click();
        const dialog = page.getByRole('dialog', { name: 'Invite a player' });
        await dialog.getByRole('button', { name: 'Make invite link' }).click();
        await expect(dialog.getByLabel('Invite link')).toHaveValue(/\/join\/link-/);
        await dialog.getByRole('button', { name: 'Copy link' }).click();
        await expect(dialog.getByRole('button', { name: 'Copied' })).toBeVisible();
        await dialog.getByRole('button', { name: 'Done' }).click();
        expect(api.requestsTo('POST', /^\/Teams\/1\/invites$/)).toHaveLength(1);
    });

    test('steps tick themselves off, and the card goes once all are done', async ({ page, api }) => {
        api.teams = [newTeam()];
        api.teams[0].members.push(member('kenji', 'Player'));
        // The mock doesn't keep added matches; this one does, so the dashboard sees it on reload.
        api.on('POST', /^\/Matches\/1$/, () => {
            api.teams[0].matches.push({ ...finishedMatch(7, 'Osaka Oni', 0, 0, '2027-01-10T19:30:00Z'), status: 'Scheduled' });
            return { json: { id: 7 } };
        });
        await api.install(page);
        await page.goto('/dashboard');

        const card = page.getByRole('region', { name: 'First steps' });
        await expect(card.getByText('2 of 3 done.')).toBeVisible();
        await expect(card.getByText('Invite your players (done)')).toBeVisible();
        await expect(card.getByText('Link your Steam account (done)')).toBeVisible();
        await expect(card.getByRole('button', { name: 'Invite players' })).toHaveCount(0);

        // Scheduling the first match finishes the list.
        await card.getByRole('button', { name: 'Add a match' }).click();
        const start = page.getByRole('dialog', { name: 'Add match' });
        await start.getByRole('button', { name: /^Schedule an upcoming match/ }).click();
        const form = page.getByRole('dialog', { name: 'Schedule a match' });
        await form.getByLabel('Opponent').fill('Osaka Oni');
        await form.getByLabel('Date and time').fill('2027-01-10T20:30');
        await form.getByRole('button', { name: 'Dust2' }).click();
        await form.getByRole('button', { name: 'Add match' }).click();
        await expect(form).toBeHidden();
        await expect(card).toBeHidden();
    });

    test('a team that is set up never sees the card', async ({ page, api }) => {
        api.teams = [team(1, 'Tokyo Ronin', 'Captain', true, { events: [teamEvent(1, 'Practice', '2026-12-22T18:00:00Z', '2026-12-22T20:00:00Z')] })];
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByRole('heading', { name: 'Recent matches' })).toBeVisible();
        await expect(page.getByRole('region', { name: 'First steps' })).toHaveCount(0);
    });

    test('a played match also counts', async ({ page, api }) => {
        api.teams = [newTeam()];
        api.teams[0].matches = [finishedMatch(1, 'Osaka Oni', 13, 9, '2026-12-01T18:00:00Z')];
        await api.install(page);
        await page.goto('/dashboard');

        const card = page.getByRole('region', { name: 'First steps' });
        await expect(card.getByText('Add your first match or event (done)')).toBeVisible();
    });

    test('hiding the card keeps it hidden for that team', async ({ page, api }) => {
        api.teams = [newTeam()];
        await api.install(page);
        await page.goto('/dashboard');

        const card = page.getByRole('region', { name: 'First steps' });
        await card.getByRole('button', { name: 'Hide first steps' }).click();
        await expect(card).toHaveCount(0);

        await page.reload();
        await expect(page.getByRole('heading', { name: 'Recent matches' })).toBeVisible();
        await expect(page.getByRole('region', { name: 'First steps' })).toHaveCount(0);
    });

    test('players do not see it', async ({ page, api }) => {
        api.teams = [newTeam('Player', false)];
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByRole('heading', { name: 'Recent matches' })).toBeVisible();
        await expect(page.getByRole('region', { name: 'First steps' })).toHaveCount(0);
    });

    test('creating a team shows the card for it', async ({ page, api }) => {
        api.teams = [];
        await api.install(page);
        await page.goto('/dashboard');

        await page.getByRole('button', { name: 'Create a team' }).click();
        const dialog = page.getByRole('dialog', { name: 'Create a new team' });
        await dialog.getByLabel('Team name').fill('Nagoya Ninjas');
        await dialog.getByRole('button', { name: 'Create team' }).click();

        const card = page.getByRole('region', { name: 'First steps' });
        await expect(card).toBeVisible();
        await expect(card.getByText(/Get Nagoya Ninjas ready to play\. 1 of 3 done\./)).toBeVisible();
    });
});
