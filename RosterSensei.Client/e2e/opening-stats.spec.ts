import { test, expect, chooseOption } from './support/fixtures';
import { finishedMatch, team, emptyOpenings, type MockApi } from './support/mock-api';
import type { OpeningSplit } from '../src/types';

const split = (advantageRounds: number, advantageWins: number, disadvantageRounds: number, disadvantageWins: number): OpeningSplit => ({
    advantageRounds,
    advantageWins,
    disadvantageRounds,
    disadvantageWins,
    advantageWinRatePercentage: advantageRounds ? Math.round(100 * advantageWins / advantageRounds) : null,
    disadvantageWinRatePercentage: disadvantageRounds ? Math.round(100 * disadvantageWins / disadvantageRounds) : null,
});

function withTeam(api: MockApi) {
    api.teams = [team(1, 'Tokyo Ronin', 'Captain', true, { matches: [finishedMatch(1, 'Kyoto Kitsune', 13, 9, '2026-10-20T18:00:00Z')] })];
}

test.describe('Win rate after the first kill', () => {
    const card = (page: import('@playwright/test').Page) => page.getByRole('region', { name: 'Win rate after the first kill' });

    test('shows 5v4 and 4v5 win rates per side and map, and opening duels per player', async ({ page, api }) => {
        withTeam(api);
        api.openings = {
            mapsWithRounds: 3,
            mapsWithoutRounds: 1,
            overall: split(30, 24, 20, 6),
            t: split(14, 10, 11, 3),
            ct: split(16, 14, 9, 3),
            maps: [
                { mapName: 'Mirage', overall: split(20, 16, 12, 4), t: split(9, 6, 7, 2), ct: split(11, 10, 5, 2) },
                { mapName: 'Inferno', overall: split(10, 8, 8, 2), t: split(5, 4, 4, 1), ct: split(5, 4, 4, 1) },
            ],
            players: [
                { userId: 'kenji', username: 'kenji', rounds: 70, openingKills: 6, firstDeaths: 9, openingSuccessPercentage: 40 },
                { userId: 'mika', username: 'mika', rounds: 70, openingKills: 11, firstDeaths: 4, openingSuccessPercentage: 73 },
            ],
        };
        await api.install(page);
        await page.goto('/statistics');

        await expect(page.getByText('From 3 imported maps. 1 older import has no round data; import that demo again to include it.')).toBeVisible();
        // Win rate and rounds won, 5v4 then 4v5.
        await expect(card(page).getByRole('row', { name: /^Both sides/ }).getByRole('cell')).toHaveText(['80%', '24 of 30', '30%', '6 of 20']);
        await expect(card(page).getByRole('row', { name: /^T/ }).getByRole('cell')).toHaveText(['71%', '10 of 14', '27%', '3 of 11']);
        await expect(card(page).getByRole('row', { name: /^CT/ }).getByRole('cell')).toHaveText(['88%', '14 of 16', '33%', '3 of 9']);

        await chooseOption(page, page.getByRole('combobox', { name: 'Map' }).first(), 'Inferno');
        await expect(card(page).getByRole('row', { name: /^Both sides/ }).getByRole('cell')).toHaveText(['80%', '8 of 10', '25%', '2 of 8']);

        const players = page.getByRole('region', { name: 'Opening duels per player' });
        // Most opening kills first.
        await expect(players.getByRole('rowheader')).toHaveText(['mika', 'kenji']);
        await expect(players.getByRole('row', { name: /^kenji/ }).getByRole('cell')).toHaveText(['6', '9', '40%', '70']);
    });

    test('asks for the demos again when they were imported before round data existed', async ({ page, api }) => {
        withTeam(api);
        api.openings = { ...emptyOpenings(), mapsWithoutRounds: 2 };
        await api.install(page);
        await page.goto('/statistics');

        await expect(page.getByText('No round data yet')).toBeVisible();
        await expect(page.getByText('Your demos were imported before round data was read. Import them again to see this.')).toBeVisible();
    });
});
