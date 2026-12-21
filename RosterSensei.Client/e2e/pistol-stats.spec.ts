import { test, expect, chooseOption } from './support/fixtures';
import { finishedMatch, team, emptyOpenings, emptyRounds, type MockApi } from './support/mock-api';
import type { HalfSplit, PistolSplit, PistolStats, RoundRate } from '../src/types';

const rate = (rounds: number, wins: number): RoundRate => ({ rounds, wins, winRatePercentage: rounds ? Math.round(100 * wins / rounds) : null });
const pistol = (pistols: RoundRate, afterWin: RoundRate, afterLoss: RoundRate): PistolSplit => ({ pistols, afterWin, afterLoss });
const half = (t: RoundRate, ct: RoundRate, both: RoundRate): HalfSplit => ({ t, ct, both });

const pistols: PistolStats = {
    all: pistol(rate(6, 4), rate(4, 3), rate(2, 0)),
    firstHalf: pistol(rate(3, 2), rate(2, 2), rate(1, 0)),
    secondHalf: pistol(rate(3, 2), rate(2, 1), rate(1, 0)),
    t: pistol(rate(3, 1), rate(1, 1), rate(2, 0)),
    ct: pistol(rate(3, 3), rate(3, 2), rate(0, 0)),
};

function withTeam(api: MockApi) {
    api.teams = [team(1, 'Tokyo Ronin', 'Captain', true, { matches: [finishedMatch(1, 'Kyoto Kitsune', 13, 9, '2026-10-20T18:00:00Z')] })];
    api.openings = { ...emptyOpenings(), mapsWithRounds: 3 };
}

test.describe('Pistol rounds and halves', () => {
    const pistolTable = (page: import('@playwright/test').Page) => page.getByRole('region', { name: 'Pistol rounds' });
    const halfTable = (page: import('@playwright/test').Page) => page.getByRole('region', { name: 'Rounds won per half and side' });
    // The card above has no map choice here, as it has no per-map numbers.
    const mapSelect = (page: import('@playwright/test').Page) => page.getByRole('combobox', { name: 'Map', exact: true }).first();

    test('shows pistol win rates, the round after them, and win rates per half and side, per map', async ({ page, api }) => {
        withTeam(api);
        api.rounds = {
            mapsWithRounds: 3,
            mapsWithoutRounds: 0,
            pistols,
            halves: {
                firstHalf: half(rate(12, 5), rate(24, 15), rate(36, 20)),
                secondHalf: half(rate(24, 12), rate(10, 6), rate(34, 18)),
                overtime: half(rate(0, 0), rate(0, 0), rate(0, 0)),
                all: half(rate(36, 17), rate(34, 21), rate(70, 38)),
            },
            maps: [
                {
                    mapName: 'Mirage',
                    pistols,
                    halves: {
                        firstHalf: half(rate(12, 5), rate(12, 8), rate(24, 13)),
                        secondHalf: half(rate(12, 6), rate(10, 6), rate(22, 12)),
                        overtime: half(rate(3, 2), rate(3, 1), rate(6, 3)),
                        all: half(rate(27, 13), rate(25, 15), rate(52, 28)),
                    },
                },
                { mapName: 'Inferno', pistols: { ...pistols, all: pistol(rate(2, 1), rate(1, 0), rate(1, 1)) }, halves: emptyRounds().halves },
            ],
        };
        await api.install(page);
        await page.goto('/statistics');

        // Win rate and rounds won: the pistol, then the round after a won and after a lost pistol.
        await expect(pistolTable(page).getByRole('row', { name: /^Both pistols/ }).getByRole('cell')).toHaveText(['67%', '4 of 6', '75%', '3 of 4', '0%', '0 of 2']);
        await expect(pistolTable(page).getByRole('row', { name: /^CT/ }).getByRole('cell')).toHaveText(['100%', '3 of 3', '67%', '2 of 3', '–', '–']);
        // T, CT and both sides; no overtime row without overtime rounds.
        await expect(halfTable(page).getByRole('rowheader')).toHaveText(['First half', 'Second half', 'All rounds']);
        await expect(halfTable(page).getByRole('row', { name: /^First half/ }).getByRole('cell')).toHaveText(['42%', '5 of 12', '63%', '15 of 24', '56%', '20 of 36']);

        await chooseOption(page, mapSelect(page), 'Mirage');
        await expect(halfTable(page).getByRole('rowheader')).toHaveText(['First half', 'Second half', 'Overtime', 'All rounds']);
        await expect(halfTable(page).getByRole('row', { name: /^Overtime/ }).getByRole('cell')).toHaveText(['67%', '2 of 3', '33%', '1 of 3', '50%', '3 of 6']);

        await chooseOption(page, mapSelect(page), 'Inferno');
        await expect(pistolTable(page).getByRole('row', { name: /^Both pistols/ }).getByRole('cell')).toHaveText(['50%', '1 of 2', '0%', '0 of 1', '100%', '1 of 1']);
    });

    test('is left out until a demo with round data is imported', async ({ page, api }) => {
        withTeam(api);
        api.openings = { ...emptyOpenings(), mapsWithoutRounds: 2 };
        await api.install(page);
        await page.goto('/statistics');

        await expect(page.getByText('No round data yet')).toBeVisible();
        await expect(page.getByText('Pistol rounds and halves')).toHaveCount(0);
    });
});
