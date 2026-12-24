import type { Page } from '@playwright/test';
import { test, expect, chooseOption, hasHorizontalScroll } from './support/fixtures';
import { strat, team, type MockApi } from './support/mock-api';

function withStrats(api: MockApi, playerIds?: (string | null)[]) {
    const tokyo = team(1, 'Tokyo Ronin', 'Captain', true);
    tokyo.stratbook.sides.T.playerIds = playerIds;
    tokyo.stratbook.strats = [
        strat(1, 'Late A split', { mapName: 'Mirage', positions: ['Palace', 'Ramp', 'Smoke CT', null, 'Hold mid'], description: 'Default, then split A.', link: 'https://youtu.be/abc', status: 'Ready' }),
        strat(2, 'Fast B', { mapName: 'Mirage', roundType: 'Pistol', positions: ['First in', 'Trade', 'Flash', 'Lurk ramp', 'Watch short'] }),
        strat(3, 'Window hold', { mapName: 'Mirage', side: 'CT', roundType: 'Setup', positions: ['B site', 'Short', 'Connector', 'A site', 'Window'] }),
    ];
    tokyo.stratbook.notes = { 1: [{ id: 5, authorId: 'kenji', authorName: 'kenji', text: 'Flash first', createdAt: '2026-12-02T18:00:00Z' }] };
    api.teams = [tokyo];
}

/** Opens the cheat sheet from the stratbook. Someone without an assignment then picks `position`. */
async function openSheet(page: Page, api: MockApi, { position, playerIds }: { position?: string; playerIds?: (string | null)[] }) {
    withStrats(api, playerIds);
    await page.addInitScript(() => {
        if (!localStorage.getItem('rs-stratbook-place')) localStorage.setItem('rs-stratbook-place', JSON.stringify({ map: 'Mirage', side: 'T' }));
    });
    await api.install(page);
    await page.goto('/stratbook');
    await page.getByRole('link', { name: 'Cheat sheet' }).click();
    if (position) await page.getByRole('button', { name: position, exact: true }).click();
}

test.describe('cheat sheet', () => {
    test('opens on the position the user is assigned to', async ({ page, api }) => {
        await openSheet(page, api, { playerIds: ['kenji', null, null, 'me', null] });
        const mine = page.getByRole('region', { name: 'Lurker on Mirage, T side' });
        await expect(mine).toContainText('Lurk ramp');

        // Standing in for someone is only for now: the next visit is back on the own position.
        await chooseOption(page, page.getByLabel('Position'), 'Entry');
        await expect(page.getByRole('region', { name: 'Entry on Mirage, T side' })).toContainText('First in');
        await page.reload();
        await expect(mine).toContainText('Lurk ramp');
    });

    test('follows the user to their other position when the side changes', async ({ page, api }) => {
        withStrats(api, ['me', null, null, null, null]);
        api.teams[0].stratbook.sides.CT.playerIds = [null, 'me', null, null, null];
        await page.addInitScript(() => localStorage.setItem('rs-stratbook-place', JSON.stringify({ map: 'Mirage', side: 'T' })));
        await api.install(page);
        await page.goto('/stratbook/cheat-sheet');
        await expect(page.getByRole('region', { name: 'Entry on Mirage, T side' })).toContainText('Palace');
        await page.locator('label').filter({ hasText: /^CT$/ }).click();
        await expect(page.getByRole('region', { name: 'B anchor on Mirage, CT side' })).toContainText('Short');
    });

    test('a new assignment replaces the position picked before', async ({ page, api }) => {
        await openSheet(page, api, { position: 'AWP' });
        await expect(page.getByRole('region', { name: 'AWP on Mirage, T side' })).toBeVisible();
        api.teams[0].stratbook.sides.T.playerIds = [null, null, 'me', null, null];
        await page.reload();
        await expect(page.getByRole('region', { name: 'Support on Mirage, T side' })).toContainText('Smoke CT');
    });

    test('shows only the picked position, on the map and side of the stratbook, and remembers it', async ({ page, api }) => {
        await openSheet(page, api, { position: 'AWP' });
        const sheet = page.getByRole('region', { name: 'AWP on Mirage, T side' });
        await expect(sheet.getByRole('listitem')).toHaveCount(2);
        await expect(sheet.getByRole('region', { name: 'Setround' })).toContainText('Hold mid');
        await expect(sheet.getByRole('region', { name: 'Pistol' })).toContainText('Watch short');
        for (const other of ['Palace', 'Smoke CT', 'First in', 'Default, then split A.']) await expect(sheet.getByText(other)).toHaveCount(0);

        // The CT side has other positions, so it asks once more.
        await page.locator('label').filter({ hasText: /^CT$/ }).click();
        await expect(page.getByText('Which position do you play on CT side?')).toBeVisible();
        await page.getByRole('button', { name: 'Rotator', exact: true }).click();
        const ct = page.getByRole('region', { name: 'Rotator on Mirage, CT side' });
        await expect(ct).toContainText('Connector');

        await page.reload();
        await expect(ct).toContainText('Window hold');
        await page.locator('label').filter({ hasText: /^T$/ }).click();
        await expect(sheet).toContainText('Hold mid');
    });

    test('switches position, and says when a strat has nothing for it', async ({ page, api }) => {
        await openSheet(page, api, { position: 'Entry' });
        await chooseOption(page, page.getByLabel('Position'), 'Lurker');
        const sheet = page.getByRole('region', { name: 'Lurker on Mirage, T side' });
        await expect(sheet).toContainText('Lurk ramp');
        await expect(sheet.getByRole('button', { name: /^Late A split/ })).toContainText('Nothing written for Lurker');
    });

    test('opening a strat shows everything, without editing', async ({ page, api }) => {
        await openSheet(page, api, { position: 'AWP' });
        await page.getByRole('button', { name: /^Late A split/ }).click();
        const details = page.getByRole('dialog', { name: 'Late A split' });
        for (const text of ['Palace', 'Smoke CT', 'Hold mid', 'Default, then split A.', 'Flash first']) await expect(details.getByText(text, { exact: true })).toBeVisible();
        await expect(details.getByRole('link', { name: /youtu\.be/ })).toBeVisible();
        for (const name of ['Edit', 'Delete']) await expect(details.getByRole('button', { name, exact: true })).toHaveCount(0);

        await page.keyboard.press('Escape');
        await expect(details).toBeHidden();
        await expect(page.getByRole('button', { name: /^Late A split/ })).toBeFocused();
    });

    test('fits a phone', async ({ page, api }) => {
        await page.setViewportSize({ width: 360, height: 740 });
        await openSheet(page, api, { position: 'AWP' });
        await expect(page.getByText('Hold mid')).toBeInViewport();
        expect(await hasHorizontalScroll(page)).toBe(false);
    });
});
