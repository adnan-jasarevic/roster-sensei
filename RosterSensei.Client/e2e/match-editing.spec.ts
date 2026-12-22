import { test, expect, chooseOption } from './support/fixtures';
import { finishedMatch, member, team, type MockApi } from './support/mock-api';
import type { Match } from '../src/types';

const daysAgo = (days: number) => new Date(Date.now() - days * 24 * 60 * 60 * 1000).toISOString();

/** A Bo3 scheduled two days ago with its expected lineup: shown as "Needs result". */
function overdueMatch(): Match {
    return {
        ...finishedMatch(5, 'Kyoto Kitsune', 0, 0, daysAgo(2)),
        status: 'Scheduled',
        playedDate: undefined,
        finalScore: null,
        matchOutcome: null,
        bestOf: 3,
        maps: [{ mapName: 'Mirage' }, { mapName: 'Nuke' }, { mapName: 'Inferno' }],
        lineup: [
            { userId: 'kenji', username: 'kenji', role: 'AWP', played: true, rating: null },
            { userId: 'mika', username: 'mika', role: 'IGL', played: true, rating: null },
            { userId: 'ren', username: 'ren', role: null, played: false, rating: null },
        ],
        version: 3,
    };
}

function withMatches(api: MockApi, role: 'Captain' | 'Player' = 'Captain') {
    const done = { ...finishedMatch(6, 'Osaka Oni', 13, 9, daysAgo(10)), tournament: 'Local LAN Cup', version: 1 };
    const t = team(1, 'Tokyo Ronin', role, role === 'Captain', { matches: [overdueMatch(), done] });
    t.members.push(member('ren', 'Player'));
    api.teams = [t];
}

test.describe('Editing matches', () => {
    test('a match that needs a result gets it from "Add result"', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add result for the match vs Kyoto Kitsune' }).click();
        const dialog = page.getByRole('dialog', { name: 'Add result vs Kyoto Kitsune' });
        // The demo comes first, but a result can be typed in.
        await expect(dialog.getByRole('button', { name: 'Choose demo file' })).toBeVisible();
        await dialog.getByRole('button', { name: /^Enter the result by hand/ }).click();

        // Starts from the match as it is, with the status already on Finished.
        await expect(dialog.getByRole('combobox', { name: 'Opponent' })).toHaveValue('Kyoto Kitsune');
        await expect(dialog.getByRole('combobox', { name: 'Status' })).toHaveText('Finished');
        await expect(dialog.getByRole('checkbox', { name: 'kenji played' })).toBeChecked();
        await expect(dialog.getByRole('checkbox', { name: 'ren played' })).not.toBeChecked();

        await dialog.getByLabel('Mirage our final score').fill('13');
        await dialog.getByLabel('Mirage opponent final score').fill('8');
        await dialog.getByLabel('Nuke our final score').fill('13');
        await dialog.getByLabel('Nuke opponent final score').fill('11');
        await expect(dialog.getByText('2 - 0', { exact: true })).toBeVisible();
        await dialog.getByLabel('Rating of kenji').fill('1,31');
        await dialog.getByRole('button', { name: 'Save result' }).click();
        await expect(dialog).toBeHidden();
        await expect(page.getByText('Result saved for the match vs Kyoto Kitsune.')).toBeVisible();

        const [request] = api.requestsTo('PUT', /^\/Matches\/1\/5$/);
        expect(request.body).toMatchObject({
            version: 3,
            status: 2,
            bestOf: 3,
            maps: [
                { mapName: 'Mirage', ourScore: 13, opponentScore: 8 },
                { mapName: 'Nuke', ourScore: 13, opponentScore: 11 },
                { mapName: 'Inferno' },
            ],
            // Roles and the substitute are kept, even though the dialog only shows who played.
            lineup: [
                { userId: 'kenji', role: 'AWP', played: true, rating: 1.31 },
                { userId: 'mika', role: 'IGL', played: true },
                { userId: 'ren', played: false },
            ],
        });

        // The row is now a result, and no longer offers "Add result".
        await expect(page.getByRole('button', { name: 'Add result for the match vs Kyoto Kitsune' })).toHaveCount(0);
        await page.getByRole('radio', { name: 'Needs result' }).check({ force: true });
        await expect(page.getByText('Nothing is waiting for a result')).toBeVisible();
    });

    test('a finished match opens filled in and saves corrections', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        await expect(dialog.getByLabel('Tournament')).toHaveValue('Local LAN Cup');
        await expect(dialog.getByLabel('Mirage our final score')).toHaveValue('13');

        await dialog.getByLabel('Mirage opponent final score').fill('11');
        await dialog.getByRole('button', { name: 'Save changes' }).click();
        await expect(dialog).toBeHidden();

        const [request] = api.requestsTo('PUT', /^\/Matches\/1\/6$/);
        expect(request.body).toMatchObject({ version: 1, status: 2, tournament: 'Local LAN Cup', maps: [{ mapName: 'Mirage', ourScore: 13, opponentScore: 11 }] });
        await expect(page.getByText('13-11')).toBeVisible();
    });

    test('a match can be cancelled, which sends no lineup and no scores', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Kyoto Kitsune' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Kyoto Kitsune' });
        await chooseOption(page, dialog.getByRole('combobox', { name: 'Status' }), 'Cancelled');
        // Only a finished match asks who played.
        await expect(dialog.getByRole('checkbox', { name: 'kenji played' })).toHaveCount(0);
        await dialog.getByRole('button', { name: 'Save changes' }).click();
        await expect(dialog).toBeHidden();

        const [request] = api.requestsTo('PUT', /^\/Matches\/1\/5$/);
        expect(request.body).toMatchObject({ status: 3, ourScore: 0, opponentScore: 0 });
        expect((request.body as { lineup?: unknown }).lineup).toBeUndefined();
    });

    test('a save over someone else\'s newer edit is refused and the list reloads', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        // Someone else saves the match while the form is open.
        api.teams[0].matches.find(m => m.id === 6)!.version = 2;
        const loadsBefore = api.requestsTo('GET', /^\/Matches\/1$/).length;

        await dialog.getByRole('button', { name: 'Save changes' }).click();

        await expect(dialog.getByText('Someone else changed this match while you were editing it. Open it again to see their changes.')).toBeVisible();
        await expect.poll(() => api.requestsTo('GET', /^\/Matches\/1$/).length).toBeGreaterThan(loadsBefore);
    });

    test('players see the matches but cannot edit them', async ({ page, api }) => {
        withMatches(api, 'Player');
        await api.install(page);
        await page.goto('/matches');

        await expect(page.getByText('vs Kyoto Kitsune')).toBeVisible();
        await expect(page.getByRole('button', { name: /^Edit the match/ })).toHaveCount(0);
        await expect(page.getByRole('button', { name: /^Add result/ })).toHaveCount(0);
    });
});

test.describe('Matches that are easy to get wrong', () => {
    test('saving again after a refused edit still does not overwrite the newer one', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        Object.assign(api.teams[0].matches.find(m => m.id === 6)!, { version: 2, tournament: 'Winter Cup' });
        const loads = api.requestsTo('GET', /^\/Matches\/1$/).length;
        await dialog.getByRole('button', { name: 'Save changes' }).click();
        await expect(dialog.getByText(/Someone else changed this match/)).toBeVisible();
        // The list behind it has the newer match by now.
        await expect(page.getByText('Winter Cup')).toBeAttached();
        expect(api.requestsTo('GET', /^\/Matches\/1$/).length).toBeGreaterThan(loads);

        await dialog.getByRole('button', { name: 'Save changes' }).click();

        await expect.poll(() => api.requestsTo('PUT', /^\/Matches\/1\/6$/).length).toBe(2);
        await expect(dialog.getByText(/Someone else changed this match/)).toBeVisible();
        expect(api.teams[0].matches.find(m => m.id === 6)!.tournament).toBe('Winter Cup');
    });

    test('a series with the same map twice keeps both scores', async ({ page, api }) => {
        withMatches(api);
        Object.assign(api.teams[0].matches.find(m => m.id === 6)!, {
            bestOf: 2, finalScore: '1 - 1',
            maps: [{ mapName: 'Mirage', ourScore: 13, opponentScore: 9 }, { mapName: 'Mirage', ourScore: 5, opponentScore: 13 }],
        });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        await expect(dialog.getByText('1 - 1', { exact: true })).toBeVisible();
        await dialog.getByRole('button', { name: 'Save changes' }).click();
        await expect(dialog).toBeHidden();

        expect(api.requestsTo('PUT', /^\/Matches\/1\/6$/)[0].body).toMatchObject({
            maps: [{ mapName: 'Mirage', ourScore: 13, opponentScore: 9 }, { mapName: 'Mirage', ourScore: 5, opponentScore: 13 }],
        });
    });

    test('a map outside the pool can be taken off a match', async ({ page, api }) => {
        withMatches(api);
        api.teams[0].matches.find(m => m.id === 6)!.maps = [{ mapName: 'Cache', ourScore: 13, opponentScore: 9 }];
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        await dialog.getByRole('button', { name: /Cache/ }).click();
        await dialog.getByRole('button', { name: 'Nuke' }).click();
        await expect(dialog.getByLabel('Nuke our final score')).toBeVisible();
        await expect(dialog.getByLabel('Cache our final score')).toHaveCount(0);
    });

    test('a result with maps but no score is not saved as a 0 - 0 draw', async ({ page, api }) => {
        withMatches(api);
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add result for the match vs Kyoto Kitsune' }).click();
        const dialog = page.getByRole('dialog', { name: 'Add result vs Kyoto Kitsune' });
        await dialog.getByRole('button', { name: /^Enter the result by hand/ }).click();
        await dialog.getByRole('button', { name: 'Save result' }).click();

        await expect(dialog.getByText('Enter the score of at least one map.')).toBeVisible();
        expect(api.requestsTo('PUT', /^\/Matches\/1\/5$/)).toHaveLength(0);

        await dialog.getByLabel('Mirage our final score').fill('13');
        await dialog.getByLabel('Mirage opponent final score').fill('8');
        await dialog.getByRole('button', { name: 'Save result' }).click();
        await expect(dialog).toBeHidden();
    });

    test('a player who left the team is listed with the others, with their stats kept', async ({ page, api }) => {
        withMatches(api);
        api.teams[0].matches.find(m => m.id === 6)!.lineup = [
            { userId: 'kenji', username: 'kenji', role: null, played: true, rating: 1.1 },
            { userId: 'gone', username: 'ghost', role: 'Entry', played: true, rating: 1.2, kills: 20 },
        ];
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Edit the match vs Osaka Oni' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit match vs Osaka Oni' });
        await expect(dialog.getByRole('checkbox', { name: 'ghost played (left the team)' })).toBeChecked();
        await expect(dialog.getByLabel('Rating of ghost')).toHaveValue('1.20');
        await dialog.getByRole('button', { name: 'Save changes' }).click();
        await expect(dialog).toBeHidden();
        expect(api.requestsTo('PUT', /^\/Matches\/1\/6$/)[0].body).toMatchObject({
            lineup: [{ userId: 'kenji' }, { userId: 'gone', role: 'Entry', played: true, rating: 1.2, kills: 20 }],
        });
    });
});
