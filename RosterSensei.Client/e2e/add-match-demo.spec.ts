import { test, expect } from './support/fixtures';
import { finishedMatch, member, team, type MockApi } from './support/mock-api';
import { DEMO, PREVIEW, fakeReader, pickDemo } from './support/demo';
import type { AddMatchFromDemosRequest, DemoImportPreview, DemoSummary, Match } from '../src/types';

const PARSER = 'demoinfocs-golang 5.3.0, reader 3';
const hoursAgo = (hours: number) => new Date(Date.now() - hours * 3_600_000).toISOString();

const NUKE: typeof DEMO = { ...DEMO, fingerprint: 'e'.repeat(64), mapName: 'de_nuke' };

const waitingMatch = (id: number, opponentName: string, scheduledDate: string): Match => ({
    id, opponentName, scheduledDate, status: 'Scheduled', type: 'Scrim', finalScore: null, matchOutcome: null, maps: [], lineup: [], version: 4,
});

/** A team whose API adds the match it's sent, like the real one. */
function withTeam(api: MockApi, matches: Match[] = [], preview: (demo: DemoSummary) => DemoImportPreview = () => PREVIEW) {
    const t = team(1, 'Tokyo Ronin', 'Captain', true, { matches });
    t.members.push(member('ren', 'Player'));
    api.teams = [t];
    api.on('GET', /^\/DemoImport\/status/, () => ({ json: { paused: false, message: null } }));
    api.on('POST', /^\/DemoImport\/1\/preview$/, request => ({ json: preview(request.postDataJSON().demo) }));
    api.on('POST', /^\/DemoImport\/1$/, request => {
        const body = request.postDataJSON() as AddMatchFromDemosRequest;
        const old = 'matchId' in body ? t.matches.find(m => m.id === body.matchId) : undefined;
        const saved: Match = {
            ...finishedMatch(old?.id ?? 50, old?.opponentName ?? ('opponentName' in body ? body.opponentName : ''), 17, 7, hoursAgo(2)),
            lineup: [{ userId: 'kenji', username: 'kenji', role: null, played: true, rating: null, kills: 23, deaths: 13, assists: 11, adr: 107.8, headshotPercentage: 56.5 }],
            importedMapOrders: body.maps.map((_, i) => i + 1),
            version: (old?.version ?? 0) + 1,
        };
        t.matches = [saved, ...t.matches.filter(m => m.id !== saved.id)];
        return { json: saved };
    });
    return t;
}

test.describe('Add match from a demo', () => {
    test('reads the demo, asks for a look, and adds the match with its stats', async ({ page, api }) => {
        withTeam(api);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog', { name: 'Add match' }));

        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await expect(dialog.getByText('Read from scrim.dem')).toBeVisible();
        await expect(dialog.getByText('Mirage', { exact: true })).toBeVisible();
        await expect(dialog.getByText('17 - 7', { exact: true })).toBeVisible();
        await expect(dialog.getByRole('row', { name: /^kenji/ })).toContainText('Maze in the demo');
        // Nothing waits for a result, so there's no question about which match it is: only the opponent can be picked.
        await expect(dialog.getByRole('combobox')).toHaveCount(1);

        // The opponent is the one thing a demo can't tell.
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();
        await expect(dialog.getByText("Enter the opponent's name.")).toBeVisible();
        await expect(dialog.getByLabel('Opponent')).toBeFocused();
        await dialog.getByLabel('Opponent').fill(' Osaka Oni ');
        await dialog.getByLabel('Played').fill('2026-11-20T19:00');
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();

        await expect(page.getByText('Match vs Osaka Oni added.')).toBeVisible();
        await expect(page.getByRole('dialog', { name: 'vs Osaka Oni' }).getByRole('row', { name: /^kenji/ })).toContainText('107.8');

        const [request] = api.requestsTo('POST', /^\/DemoImport\/1$/);
        expect(request.body).toEqual({
            opponentName: 'Osaka Oni',
            scheduledDate: '2026-11-20T18:00:00.000Z',
            type: 1,
            bestOf: 1,
            maps: [{
                demo: { ...DEMO, parserVersion: PARSER },
                ourSide: 1,
                players: [{ steamId: '76561198212412773', userId: 'kenji' }, { steamId: '76561198182462587', userId: null }],
            }],
            coaches: [{ name: 'Kairi', steamId: '76561197995658520' }],
        });
        expect(api.requests.every(r => !JSON.stringify(r.body ?? '').includes('PBDEMS2'))).toBe(true);
    });

    test('something wrong can be fixed: the side, the players and the demo itself', async ({ page, api }) => {
        withTeam(api);
        await fakeReader(page, { byFile: { 'wrong.dem': NUKE, 'right.dem': DEMO } });
        await api.install(page);
        await page.goto('/dashboard');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'), 'wrong.dem');
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await dialog.getByRole('button', { name: "Something's wrong" }).click();
        await pickDemo(dialog, 'right.dem', 'Another demo for this map');
        await expect(dialog.getByText('Mirage', { exact: true })).toBeVisible();
        await expect(dialog.getByText('17 - 7', { exact: true })).toBeVisible();

        await dialog.getByRole('button', { name: "Something's wrong" }).click();
        await dialog.getByRole('radio', { name: 'forkyz' }).check({ force: true });
        await expect(dialog.getByText('Mirage', { exact: true })).toBeVisible();
        await expect(dialog.getByText('7 - 17', { exact: true })).toBeVisible();
        // The other side's coach left with it.
        await expect(dialog.getByText('No coach.')).toBeVisible();

        // Nobody on this side is known yet, so there would be nothing to save.
        await dialog.getByRole('button', { name: 'Done fixing' }).click();
        await dialog.getByLabel('Opponent').fill('Osaka Oni');
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();
        await expect(dialog.getByText('Say who at least one player on Mirage is, so there are stats to save.')).toBeVisible();
        await dialog.getByRole('combobox', { name: 'Team member for forkyz' }).click();
        await page.getByRole('option', { name: 'ren' }).click();
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();
        await expect(page.getByText('Match vs Osaka Oni added.')).toBeVisible();

        const body = api.requestsTo('POST', /^\/DemoImport\/1$/)[0].body as AddMatchFromDemosRequest;
        expect(body.maps).toHaveLength(1);
        expect(body.maps[0]).toMatchObject({ demo: { mapName: 'de_mirage' }, ourSide: 0, players: [{ steamId: '76561198339617378', userId: 'ren' }] });
        expect(body.coaches).toEqual([]);
    });

    test('a series takes one demo per map and is saved once', async ({ page, api }) => {
        withTeam(api);
        await fakeReader(page, { byFile: { 'map1.dem': DEMO, 'map2.dem': NUKE } });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'), 'map1.dem');
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await dialog.getByRole('button', { name: "Something's wrong" }).click();
        await dialog.getByRole('combobox', { name: 'Team member for szarkira' }).click();
        await page.getByRole('option', { name: 'ren' }).click();
        await dialog.getByRole('button', { name: 'Done fixing' }).click();

        // The same demo twice is caught before anything is saved.
        await pickDemo(dialog, 'map1.dem', 'Demo of the next map');
        await expect(dialog.getByText('This demo is already here as map 1. Choose the demo of another map.')).toBeVisible();

        await pickDemo(dialog, 'map2.dem', 'Demo of the next map');
        await expect(dialog.getByRole('radio', { name: '2. Nuke 17-7' })).toBeChecked();
        // The pick from map 1 carries over, the format follows the number of maps, and the score counts maps.
        await expect(dialog.getByRole('row', { name: /^ren/ })).toContainText('szarkira in the demo');
        await expect(dialog.getByRole('radio', { name: 'Bo3' })).toBeChecked();
        await expect(dialog.getByRole('radio', { name: 'Bo1' })).toBeDisabled();
        await expect(dialog.getByText('2 - 0', { exact: true })).toBeVisible();

        await dialog.getByLabel('Opponent').fill('Osaka Oni');
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();
        await expect(page.getByText('Match vs Osaka Oni added.')).toBeVisible();

        const requests = api.requestsTo('POST', /^\/DemoImport\/1$/);
        expect(requests).toHaveLength(1);
        const body = requests[0].body as AddMatchFromDemosRequest;
        expect(body.bestOf).toBe(3);
        expect(body.maps.map(m => m.demo.mapName)).toEqual(['de_mirage', 'de_nuke']);
        expect(body.coaches).toHaveLength(1);
    });

    test('a match waiting for its result is offered, so it is not added twice', async ({ page, api }) => {
        withTeam(api, [waitingMatch(5, 'Kyoto Kitsune', hoursAgo(2)), waitingMatch(6, 'Nagoya Nine', hoursAgo(24 * 9))]);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'));
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        const which = dialog.getByRole('combobox', { name: 'Which match is this?' });

        // The scrim from two hours ago is the likely one. It brings its own opponent and date.
        await expect(which).toContainText('vs Kyoto Kitsune');
        await expect(dialog.getByLabel('Opponent')).toHaveCount(0);
        await expect(dialog.getByLabel('Played')).toHaveCount(0);
        await which.click();
        await page.getByRole('option', { name: 'A new match' }).click();
        await expect(dialog.getByLabel('Opponent')).toBeVisible();
        await which.click();
        await page.getByRole('option', { name: /Kyoto Kitsune/ }).click();

        await dialog.getByRole('button', { name: 'Looks right, save result' }).click();
        await expect(page.getByText('Result saved for the match vs Kyoto Kitsune.')).toBeVisible();

        const body = api.requestsTo('POST', /^\/DemoImport\/1$/)[0].body;
        expect(body).toMatchObject({ matchId: 5, version: 4, bestOf: 1 });
        expect(body).not.toHaveProperty('opponentName');
    });

    test('Add result starts with the demo too', async ({ page, api }) => {
        withTeam(api, [waitingMatch(5, 'Kyoto Kitsune', hoursAgo(50))]);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add result for the match vs Kyoto Kitsune' }).click();
        const start = page.getByRole('dialog', { name: 'Add result vs Kyoto Kitsune' });
        await expect(start.getByRole('button', { name: /^Schedule/ })).toHaveCount(0);
        await pickDemo(start);
        await page.getByRole('button', { name: 'Looks right, save result' }).click();
        await expect(page.getByText('Result saved for the match vs Kyoto Kitsune.')).toBeVisible();
        expect(api.requestsTo('POST', /^\/DemoImport\/1$/)[0].body).toMatchObject({ matchId: 5, version: 4 });
    });

    test('a demo nobody is linked in opens ready to be fixed', async ({ page, api }) => {
        const unknown = structuredClone(PREVIEW);
        unknown.ourSide = null;
        unknown.sides[1].players.forEach(p => { p.userId = null; p.username = null; });
        withTeam(api, [], () => unknown);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'));

        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await expect(dialog.getByText(/No player in this demo has a Steam account linked to your team/)).toBeVisible();
        await expect(dialog.getByRole('group', { name: 'Which side is your team?' })).toBeVisible();
    });

    test('a demo that cannot be read leaves the other ways open', async ({ page, api }) => {
        withTeam(api);
        await fakeReader(page, { failure: { message: 'unknown entity class', patchVersion: 14300 } });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        const dialog = page.getByRole('dialog', { name: 'Add match' });
        await pickDemo(dialog);

        await expect(dialog.getByText(/Couldn't read this demo: unknown entity class/)).toBeVisible();
        await dialog.getByRole('button', { name: /^Enter the result by hand/ }).click();
        await expect(page.getByRole('dialog', { name: 'Add a result by hand' })).toBeVisible();
    });

    test('the API refusing the match keeps everything on screen', async ({ page, api }) => {
        withTeam(api);
        api.fail('POST', /^\/DemoImport\/1$/, 400, 'This demo was already imported for the match against Friends.');
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'));
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await dialog.getByLabel('Opponent').fill('Osaka Oni');
        await dialog.getByRole('button', { name: 'Looks right, add match' }).click();

        await expect(dialog.getByText('This demo was already imported for the match against Friends.')).toBeVisible();
        await expect(dialog.getByLabel('Opponent')).toHaveValue('Osaka Oni');
    });
});

test.describe('Add match from a demo, when things overlap', () => {
    test('switching the side keeps a coach who was already saved on the match', async ({ page, api }) => {
        const waiting = { ...waitingMatch(5, 'Kyoto Kitsune', hoursAgo(2)), coaches: [{ userId: null, displayName: 'Kairi', steamId: '76561197995658520' }] };
        withTeam(api, [waiting]);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add result for the match vs Kyoto Kitsune' }).click();
        await pickDemo(page.getByRole('dialog'));
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await dialog.getByRole('button', { name: "Something's wrong" }).click();
        await dialog.getByRole('radio', { name: 'forkyz' }).check({ force: true });

        await expect(dialog.getByRole('list', { name: 'Coaches of this match' })).toContainText('Kairi');
    });

    test('replacing a demo keeps a coach who is in another map\'s demo', async ({ page, api }) => {
        const noCoach = structuredClone(PREVIEW);
        noCoach.sides[1].coaches = [];
        withTeam(api, [], demo => (demo.mapName === 'de_inferno' ? noCoach : PREVIEW));
        const INFERNO: typeof DEMO = { ...DEMO, fingerprint: 'd'.repeat(64), mapName: 'de_inferno' };
        await fakeReader(page, { byFile: { 'map1.dem': DEMO, 'map2.dem': NUKE, 'other.dem': INFERNO } });
        await api.install(page);
        await page.goto('/matches');

        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'), 'map1.dem');
        const dialog = page.getByRole('dialog', { name: 'Does this look right?' });
        await pickDemo(dialog, 'map2.dem', 'Demo of the next map');
        await dialog.getByRole('button', { name: "Something's wrong" }).click();
        await pickDemo(dialog, 'other.dem', 'Another demo for this map');

        await expect(dialog.getByRole('radio', { name: '2. Inferno 17-7' })).toBeChecked();
        await expect(dialog.getByRole('list', { name: 'Coaches of this match' })).toContainText('Kairi');
    });

    test('the waiting match is found even when the list loads after the demo was picked', async ({ page, api }) => {
        withTeam(api, [waitingMatch(5, 'Kyoto Kitsune', hoursAgo(2))]);
        await fakeReader(page, { summary: DEMO });
        await api.install(page);
        await page.goto('/dashboard');

        const list = api.hold('GET', /^\/Matches\/1$/);
        const preview = api.hold('POST', /^\/DemoImport\/1\/preview$/);
        await page.getByRole('button', { name: 'Add match' }).click();
        await pickDemo(page.getByRole('dialog'));
        await preview.requested;
        const loaded = page.waitForResponse(/\/Matches\/1$/);
        list.release();
        await (await loaded).finished();
        preview.release({ json: PREVIEW });

        await expect(page.getByRole('combobox', { name: 'Which match is this?' })).toContainText('vs Kyoto Kitsune');
    });
});
