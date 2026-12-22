import type { Page } from '@playwright/test';
import { test, expect, addMatchByHand, chooseOption, focused, hasHorizontalScroll } from './support/fixtures';
import { finishedMatch, opponent, team, type MockApi } from './support/mock-api';

const map = (mapName: string, wins: number, losses: number, roundsWon: number, roundsLost: number) => ({
    mapName, played: wins + losses, wins, losses, draws: 0, roundsWon, roundsLost, winRatePercentage: Math.round((wins / (wins + losses)) * 100),
});

function withOpponents(api: MockApi, role: 'Captain' | 'Player' = 'Captain') {
    const match = { ...finishedMatch(5, 'Natus Vincere', 13, 9, '2026-10-20T18:00:00Z'), opponentId: 1 };
    api.teams = [team(1, 'Tokyo Ronin', role, role === 'Captain', {
        matches: [match],
        opponents: [
            opponent(1, 'Natus Vincere', {
                played: 3, wins: 2, losses: 1, notes: 'Bans Nuke.\nSlow on T side.',
                recentResults: [
                    { matchId: 5, date: '2026-10-20T18:00:00Z', type: 'Official', tournament: 'Kanto League', finalScore: '13 - 9', matchOutcome: 'Win' },
                    { matchId: 4, date: '2026-10-10T18:00:00Z', type: 'Scrim', finalScore: '7 - 13', matchOutcome: 'Loss' },
                    { matchId: 3, date: '2026-10-01T18:00:00Z', type: 'Scrim', finalScore: '13 - 2', matchOutcome: 'Win' },
                ],
                maps: [map('Mirage', 2, 0, 26, 11), map('Nuke', 0, 1, 7, 13)],
            }),
            opponent(2, 'NAVI', { played: 1, wins: 1 }),
            opponent(3, 'Osaka Oni', { upcoming: [{ matchId: 9, date: '2099-01-01T18:00:00Z', type: 'Scrim' }] }),
        ],
    })];
}

async function openOpponent(page: Page, api: MockApi, id = 1) {
    await api.install(page);
    await page.goto(`/matches/opponents/${id}`);
}

test.describe('opponents', () => {
    test('lists every opponent with its record, and finds one by any of its names', async ({ page, api }) => {
        withOpponents(api);
        api.teams[0].opponents[2].otherNames = [{ id: 20, name: 'The Demons' }];
        await api.install(page);
        await page.goto('/matches');
        await page.getByRole('navigation', { name: 'Matches and opponents' }).getByRole('link', { name: 'Opponents' }).click();

        await expect(page.getByRole('heading', { name: 'Opponents', level: 1 })).toBeVisible();
        const rows = page.getByRole('main').getByRole('listitem');
        await expect(rows).toHaveCount(3);
        await expect(rows.first()).toContainText('2 wins, 1 loss');
        await expect(rows.first()).toContainText('Last results, oldest first: Win, Loss, Win');

        await page.getByLabel('Search opponents').fill('demon');
        await expect(rows).toHaveCount(1);
        await expect(rows).toContainText('Osaka Oni');
        await page.getByLabel('Search opponents').fill('nobody');
        await page.getByRole('button', { name: 'Clear search' }).click();
        await expect(rows).toHaveCount(3);
    });

    test('shows results and maps, and a result opens its match and leads back', async ({ page, api }) => {
        withOpponents(api);
        await openOpponent(page, api);

        await expect(page.getByRole('heading', { name: 'Natus Vincere', level: 1 })).toBeVisible();
        await expect(page.getByRole('row', { name: 'Mirage 2W 0L 26-11 100%' })).toBeVisible();
        await page.getByRole('link', { name: /Oct 20, 2026/ }).click();
        const details = page.getByRole('dialog', { name: 'vs Natus Vincere' });
        await details.getByRole('link', { name: 'Record and scouting notes for Natus Vincere' }).click();
        await expect(page).toHaveURL(/\/matches\/opponents\/1$/);
    });

    test('scouting notes are edited in place, and a newer change is never overwritten', async ({ page, api }) => {
        withOpponents(api);
        await openOpponent(page, api);

        await page.getByRole('button', { name: 'Edit scouting notes' }).click();
        const field = page.getByLabel('Scouting notes', { exact: true }).and(page.locator('textarea'));
        await expect(field).toBeFocused();
        await field.fill('Bans Inferno.');
        await page.getByRole('button', { name: 'Save notes' }).click();
        await expect(page.getByText('Bans Inferno.')).toBeVisible();
        await expect(field).toHaveCount(0);
        await expect(focused(page)).toHaveAttribute('aria-label', 'Scouting notes');

        await page.getByRole('button', { name: 'Edit scouting notes' }).click();
        Object.assign(api.teams[0].opponents[0], { notes: 'From a teammate', version: 9 });
        await field.fill('Mine');
        await page.getByRole('button', { name: 'Save notes' }).click();
        await expect(page.getByRole('alert')).toContainText('Someone else changed this opponent');
        await expect(field).toHaveValue('Mine');
        await page.getByRole('button', { name: 'Cancel' }).click();
        await expect(page.getByText('From a teammate')).toBeVisible();
    });

    test('renaming keeps the old name, which can be taken off', async ({ page, api }) => {
        withOpponents(api);
        await openOpponent(page, api, 2);

        await page.getByRole('button', { name: 'Rename' }).click();
        const dialog = page.getByRole('dialog', { name: 'Rename NAVI' });
        await dialog.getByLabel('Name').fill(' ');
        await dialog.getByRole('button', { name: 'Rename' }).click();
        await expect(dialog.getByText("Enter the opponent's name.")).toBeVisible();
        await dialog.getByLabel('Name').fill('NAVI Junior');
        await dialog.getByRole('button', { name: 'Rename' }).click();

        await expect(page.getByRole('heading', { name: 'NAVI Junior', level: 1 })).toBeVisible();
        await expect(page.getByRole('list', { name: 'Also known as' })).toHaveText('NAVI');
        await page.getByRole('button', { name: 'Remove the name NAVI' }).click();
        await page.getByRole('dialog', { name: 'Remove the name NAVI?' }).getByRole('button', { name: 'Remove name' }).click();
        await expect(page.getByText('Also known as')).toHaveCount(0);
    });

    test('two names of one team merge into the picked one', async ({ page, api }) => {
        withOpponents(api);
        await openOpponent(page, api, 2);

        await page.getByRole('button', { name: 'Merge' }).click();
        const dialog = page.getByRole('dialog', { name: 'Merge NAVI' });
        await dialog.getByRole('button', { name: 'Merge' }).click();
        await expect(dialog.getByText('Pick an opponent.')).toBeVisible();
        await chooseOption(page, dialog.getByRole('combobox', { name: 'Same team as' }), 'Natus Vincere');
        await expect(dialog).toContainText('Matches and notes of NAVI move to Natus Vincere');
        await dialog.getByRole('button', { name: 'Merge' }).click();

        await expect(page).toHaveURL(/\/matches\/opponents\/1$/);
        await expect(page.getByRole('heading', { name: 'Natus Vincere', level: 1 })).toBeVisible();
        await expect(page.getByText('3 wins, 1 loss')).toBeVisible();
        // Gone from the list, and its old address says so.
        await page.getByRole('link', { name: 'All opponents' }).click();
        await expect(page.getByRole('main').getByRole('listitem')).toHaveCount(2);
        await page.goto('/matches/opponents/2');
        await expect(page.getByRole('heading', { name: 'Opponent not found' })).toBeVisible();
    });

    test('a Player reads everything but changes nothing', async ({ page, api }) => {
        withOpponents(api, 'Player');
        api.teams[0].opponents[0].otherNames = [{ id: 20, name: 'NaVi' }];
        await openOpponent(page, api);

        await expect(page.getByText('Slow on T side.')).toBeVisible();
        await expect(page.getByRole('list', { name: 'Also known as' })).toHaveText('NaVi');
        await expect(page.getByRole('main').getByRole('button')).toHaveCount(0);
    });

    test('adding a match suggests opponents already played', async ({ page, api }) => {
        withOpponents(api);
        await api.install(page);
        await page.goto('/matches');
        const dialog = await addMatchByHand(page, 'upcoming');

        const listId = await dialog.getByLabel('Opponent').getAttribute('list');
        await expect(page.locator(`[id="${listId}"] option`)).toHaveCount(1);
        await expect(page.locator(`[id="${listId}"] option`)).toHaveAttribute('value', 'Natus Vincere');
    });

    test('fits a phone, with long names', async ({ page, api }) => {
        withOpponents(api);
        Object.assign(api.teams[0].opponents[0], { name: 'Averyveryverylongopponentname'.repeat(3), otherNames: [{ id: 20, name: 'Anotherlongname'.repeat(5) }] });
        await page.setViewportSize({ width: 320, height: 700 });
        await openOpponent(page, api);
        await expect(page.getByRole('heading', { name: 'Maps' })).toBeVisible();
        expect(await hasHorizontalScroll(page)).toBe(false);
        await page.getByRole('link', { name: 'All opponents' }).click();
        await expect(page.getByRole('main').getByRole('listitem')).toHaveCount(3);
        expect(await hasHorizontalScroll(page)).toBe(false);
    });
});
