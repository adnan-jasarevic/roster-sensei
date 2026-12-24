import type { Page } from '@playwright/test';
import { test, expect, chooseOption, hasHorizontalScroll } from './support/fixtures';
import { strat, team, type MockApi } from './support/mock-api';

function withStrats(api: MockApi, role: 'Captain' | 'Player' = 'Captain') {
    const tokyo = team(1, 'Tokyo Ronin', role, role === 'Captain');
    tokyo.stratbook.strats = [
        strat(1, 'Late A split', { mapName: 'Mirage', positions: ['Palace', 'Ramp', 'Smoke CT', null, 'Mid'], description: 'Default, then split A.', link: 'https://youtu.be/abc', status: 'Ready' }),
        strat(2, 'Fast B', { mapName: 'Mirage', roundType: 'Pistol' }),
        strat(3, 'Window hold', { mapName: 'Mirage', side: 'CT', roundType: 'Setup' }),
        strat(4, 'Banana take', { mapName: 'Inferno' }),
    ];
    tokyo.stratbook.notes = { 1: [{ id: 5, authorId: 'kenji', authorName: 'kenji', text: 'Flash first', createdAt: '2026-12-02T18:00:00Z' }] };
    api.teams = [tokyo];
}

const pick = (page: Page, name: string) => page.locator('label').filter({ hasText: new RegExp(`^${name}\\d*$`) }).click();

test.describe('stratbook', () => {
    test('shows the strats of the picked map and side, and remembers the pick', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await expect(page.getByText('No T strats on Ancient yet')).toBeVisible();

        await pick(page, 'Mirage');
        const rows = page.getByRole('table').locator('tbody tr');
        await expect(rows).toHaveCount(2);
        await expect(rows.first()).toContainText('Late A split');
        await expect(rows.first()).toContainText('Smoke CT');
        await expect(rows.first()).toContainText('1 note');
        await expect(rows.first().getByRole('link', { name: /youtu\.be/ })).toHaveAttribute('rel', 'noopener noreferrer');

        await pick(page, 'CT side');
        await expect(rows).toHaveCount(1);
        await expect(rows).toContainText('Window hold');

        await page.reload();
        await expect(rows).toContainText('Window hold');

        await pick(page, 'T side');
        await chooseOption(page, page.getByRole('combobox', { name: 'Round type' }), 'Pistol');
        await expect(rows).toHaveCount(1);
        await expect(rows).toContainText('Fast B');
    });

    test('a manager adds, edits and deletes a strat', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');

        await page.getByRole('button', { name: 'Add strat' }).first().click();
        const form = page.getByRole('dialog', { name: 'Add strat' });
        await form.getByRole('button', { name: 'Add strat' }).click();
        await expect(form.getByText('Give the strat a name.')).toBeVisible();
        await form.getByLabel('Name').fill('Ramp rush');
        await form.getByLabel(/^Entry/).fill('First in');
        await form.getByLabel(/^Link/).fill('javascript:alert(1)');
        await form.getByRole('button', { name: 'Add strat' }).click();
        await expect(form.getByText('Paste a full web address, starting with https://')).toBeVisible();
        await form.getByLabel(/^Link/).fill('');
        await chooseOption(page, form.getByLabel('Map'), 'Nuke');
        await form.getByRole('button', { name: 'Add strat' }).click();

        // The page moves to the map the strat was added to.
        await expect(form).toBeHidden();
        await page.getByRole('table').getByRole('button', { name: 'Ramp rush' }).click();
        const details = page.getByRole('dialog', { name: 'Ramp rush' });
        await expect(details).toContainText('Nuke · T side · Setround');
        await expect(details).toContainText('First in');

        await details.getByRole('button', { name: 'Edit' }).click();
        const edit = page.getByRole('dialog', { name: 'Edit Ramp rush' });
        await edit.locator('label').filter({ hasText: /^Ready$/ }).click();
        await edit.getByRole('button', { name: 'Save strat' }).click();
        await expect(details.getByText('Ready', { exact: true })).toBeVisible();

        await details.getByRole('button', { name: 'Delete' }).click();
        await page.getByRole('button', { name: 'Delete strat' }).click();
        await expect(page.getByText('No T strats on Nuke yet')).toBeVisible();
        expect(api.teams[0].stratbook.strats.map(s => s.name)).not.toContain('Ramp rush');
    });

    test('saving over newer changes is refused and keeps what was typed', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByRole('button', { name: 'Fast B' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Edit' }).click();
        const edit = page.getByRole('dialog', { name: /^Edit / });
        await edit.getByLabel('Name').fill('Faster B');

        Object.assign(api.teams[0].stratbook.strats[1], { name: 'B with smokes', version: 1 });
        await edit.getByRole('button', { name: 'Save strat' }).click();

        await expect(edit.getByRole('alert')).toContainText('Someone else changed this strat');
        await expect(edit.getByLabel('Name')).toHaveValue('Faster B');
        expect(api.teams[0].stratbook.strats[1].name).toBe('B with smokes');
    });

    test('a player reads strats, adds notes and deletes only their own', async ({ page, api }) => {
        withStrats(api, 'Player');
        await api.install(page);
        await page.goto('/stratbook');
        for (const name of ['Add strat', 'Positions', 'Round types']) await expect(page.getByRole('button', { name })).toHaveCount(0);

        await pick(page, 'Mirage');
        await page.getByRole('button', { name: 'Late A split' }).click();
        const details = page.getByRole('dialog', { name: 'Late A split' });
        await expect(details.getByText('Flash first')).toBeVisible();
        await expect(details.getByRole('button', { name: 'Edit' })).toHaveCount(0);
        await expect(details.getByRole('button', { name: 'Delete the note by kenji' })).toHaveCount(0);

        await details.getByLabel('Add a note').fill('Can I take ramp?');
        await details.getByRole('button', { name: 'Add note' }).click();
        await expect(details.getByText('Can I take ramp?')).toBeVisible();
        await expect(details.getByLabel('Add a note')).toHaveValue('');

        await details.getByRole('button', { name: 'Delete the note by sensei' }).click();
        await page.getByRole('button', { name: 'Delete note', exact: true }).click();
        await expect(details.getByText('Can I take ramp?')).toHaveCount(0);
        await expect(details.getByText('Flash first')).toBeVisible();
    });

    test('positions are renamed and round types added and removed', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');

        await page.getByRole('button', { name: 'Positions' }).click();
        const positions = page.getByRole('dialog', { name: 'Positions' });
        await positions.getByLabel('Position 2').fill('Rifler');
        await positions.getByRole('button', { name: 'Save positions' }).click();
        await expect(page.getByRole('columnheader', { name: 'Rifler' })).toBeVisible();

        await page.getByRole('button', { name: 'Round types' }).click();
        const types = page.getByRole('dialog', { name: 'Round types' });
        await types.getByLabel('New round type').fill('setup');
        await types.getByRole('button', { name: 'Add', exact: true }).click();
        await expect(types.getByRole('alert')).toContainText("There's already a round type with this name.");
        await types.getByLabel('New round type').fill('Eco');
        await types.getByRole('button', { name: 'Add', exact: true }).click();
        await expect(types.getByText('Not used yet')).toBeVisible();
        await types.getByRole('button', { name: 'Remove Eco' }).click();
        await page.getByRole('button', { name: 'Remove type' }).click();
        await expect(types.getByText('None yet.')).toBeVisible();
    });

    test('a manager assigns players to positions, one position each', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');

        await page.getByRole('button', { name: 'Positions' }).click();
        const positions = page.getByRole('dialog', { name: 'Positions' });
        await chooseOption(page, positions.getByLabel('Player 1'), 'kenji');
        await chooseOption(page, positions.getByLabel('Player 3'), 'mika');
        // Moving kenji to another position takes them off the first one.
        await chooseOption(page, positions.getByLabel('Player 5'), 'kenji');
        await expect(positions.getByLabel('Player 1')).toContainText('Nobody');
        await positions.getByRole('button', { name: 'Save positions' }).click();

        await expect(page.getByRole('columnheader', { name: 'AWP' })).toContainText('kenji');
        await expect(page.getByRole('columnheader', { name: 'Support' })).toContainText('mika');
        expect(api.teams[0].stratbook.playerIds).toEqual([null, null, 'mika', null, 'kenji']);

        await page.getByRole('button', { name: 'Late A split' }).click();
        await expect(page.getByRole('dialog', { name: 'Late A split' }).getByText('kenji').first()).toBeVisible();
    });

    test('fits a phone, with only the table scrolling sideways', async ({ page, api }) => {
        withStrats(api);
        await page.setViewportSize({ width: 360, height: 740 });
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await expect(page.getByRole('table')).toBeVisible();
        expect(await hasHorizontalScroll(page)).toBe(false);
    });

    test('guests get sample strats they can change', async ({ page, api }) => {
        await api.install(page, { signedIn: false });
        await page.goto('/login');
        await page.getByRole('button', { name: /try it without signing in/i }).click();
        await page.getByRole('dialog', { name: 'Guided tour' }).getByRole('button', { name: 'Skip tour' }).click();
        await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Stratbook' }).click();
        await pick(page, 'Mirage');
        await page.getByRole('button', { name: 'Fast B apps' }).click();
        const details = page.getByRole('dialog', { name: 'Fast B apps' });
        await expect(details.getByText('Can I keep the deagle for this one? Feels faster.')).toBeVisible();
        await details.getByLabel('Add a note').fill('Nice');
        await details.getByRole('button', { name: 'Add note' }).click();
        await expect(details.getByText('Nice', { exact: true })).toBeVisible();
    });
});
