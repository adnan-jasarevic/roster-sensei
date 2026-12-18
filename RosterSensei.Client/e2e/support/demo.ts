import type { Locator, Page } from '@playwright/test';
import type { DemoImportPreview, DemoSummary } from '../../src/types';

// The real reader runs Go compiled to WebAssembly in a worker. These tests swap the worker for a
// stand-in that answers with a fixed scoreboard, so they check the dialog and what it sends.
export const DEMO: Omit<DemoSummary, 'parserVersion'> = {
    patchVersion: 14175,
    fingerprint: 'f'.repeat(64),
    mapName: 'de_mirage',
    rounds: 24,
    sides: [
        {
            score: 7, firstHalf: 4, secondHalf: 3, coaches: [],
            players: [{ steamId: '76561198339617378', name: 'forkyz', kills: 16, deaths: 19, assists: 6, damage: 2154, headshotKills: 13 }],
        },
        {
            score: 17, firstHalf: 8, secondHalf: 9,
            coaches: [{ steamId: '76561197995658520', name: 'Kairi' }],
            players: [
                { steamId: '76561198212412773', name: 'Maze', kills: 23, deaths: 13, assists: 11, damage: 2588, headshotKills: 13 },
                { steamId: '76561198182462587', name: 'szarkira', kills: 16, deaths: 12, assists: 7, damage: 1808, headshotKills: 11 },
            ],
        },
    ],
    // Side 1 wins the first 17 rounds and loses a player first in every third round.
    roundLog: Array.from({ length: 24 }, (_, i) => ({
        number: i + 1,
        winner: i < 17 ? 1 : 0,
        ctSide: i < 12 ? 1 : 0,
        firstDeathSide: i % 3 === 0 ? 1 : 0,
    })),
};

export const PREVIEW: DemoImportPreview = {
    ourSide: 1,
    mapOrder: 1,
    replacesImport: false,
    sides: [
        { score: 7, firstHalf: 4, secondHalf: 3, coaches: [], players: [{ steamId: '76561198339617378', name: 'forkyz', kills: 16, deaths: 19, assists: 6, adr: 89.8, headshotPercentage: 81.3, userId: null, username: null, canPlay: true }] },
        {
            score: 17, firstHalf: 8, secondHalf: 9,
            coaches: [{ steamId: '76561197995658520', name: 'Kairi', userId: null, username: null }],
            players: [
                { steamId: '76561198212412773', name: 'Maze', kills: 23, deaths: 13, assists: 11, adr: 107.8, headshotPercentage: 56.5, userId: 'kenji', username: 'kenji', canPlay: true },
                { steamId: '76561198182462587', name: 'szarkira', kills: 16, deaths: 12, assists: 7, adr: 75.3, headshotPercentage: 68.8, userId: null, username: null, canPlay: true },
            ],
        },
    ],
    coaches: [{ userId: null, displayName: 'Kairi', steamId: '76561197995658520' }],
};

export async function fakeReader(page: Page, outcome: { summary?: typeof DEMO; byFile?: Record<string, typeof DEMO>; failure?: { message: string; patchVersion: number | null } }) {
    const script = `
        self.onmessage = ({ data }) => {
            self.postMessage({ type: 'progress', value: 0.5 });
            const outcome = ${JSON.stringify(outcome)};
            const summary = outcome.byFile?.[data.file.name] ?? outcome.summary;
            if (summary) self.postMessage({ type: 'done', summary });
            else self.postMessage({ type: 'failed', ...outcome.failure });
        };`;
    await page.route('**/demo-reader/worker.js', route => route.fulfill({ contentType: 'text/javascript', body: script }));
}

/** Picks a demo in a dialog's file input. The fake reader never looks inside. */
export const pickDemo = (dialog: Locator, name = 'scrim.dem', input = 'Demo file') =>
    dialog.getByLabel(input, { exact: true }).setInputFiles({ name, mimeType: 'application/octet-stream', buffer: Buffer.from('PBDEMS2') });
