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
        withStrats(api, 'Player');
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Ancient');
        await expect(page.getByText('No T strats on Ancient yet')).toBeVisible();

        await pick(page, 'Mirage');
        const rows = page.getByRole('table').locator('tbody tr');
        await expect(rows).toHaveCount(2);
        await expect(rows.first()).toContainText('Late A split');
        await expect(rows.first()).toContainText('Smoke CT');
        await expect(rows.first().getByRole('button', { name: 'Open Late A split, 1 note' })).toBeVisible();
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

    test('a manager writes a new strat straight into the table', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        const book = api.teams[0].stratbook;

        await page.getByRole('button', { name: 'Add strat' }).click();
        await expect(page.getByLabel('Name, New strat')).toBeFocused();
        // Without a name it waits, and says so.
        const width = async () => (await page.getByLabel('Entry, Fast B').boundingBox())!.width;
        const widthBefore = await width();
        await page.getByLabel('Entry, New strat').fill('First in');
        await page.getByLabel('Entry, New strat').blur();
        await expect(page.getByText('Give this strat a name to save it.')).toBeVisible();
        expect(await width()).toBe(widthBefore);
        await expect(page.getByLabel('Name, New strat')).toHaveAttribute('placeholder', 'Needs a name');
        expect(book.strats).toHaveLength(4);

        // Tab saves it and goes on to the next cell, which keeps the focus and what is typed meanwhile.
        await page.getByLabel('Name, New strat').fill('Ramp rush');
        await page.keyboard.press('Tab');
        await page.keyboard.type(' now');
        await page.keyboard.press('Tab');
        await page.keyboard.type('Second in');
        await expect(page.getByLabel('Second, Ramp rush')).toBeFocused();
        await chooseOption(page, page.getByRole('combobox', { name: 'Type, Ramp rush' }), 'Forcebuy');
        await chooseOption(page, page.getByRole('combobox', { name: 'Status, Ramp rush' }), 'Ready');
        await expect(page.getByRole('status').filter({ hasText: 'All changes saved' })).toBeVisible();
        expect(book.strats).toHaveLength(5);
        expect(book.strats[4]).toMatchObject({ name: 'Ramp rush', mapName: 'Mirage', side: 'T', roundType: 'Forcebuy', status: 'Ready', positions: ['First in now', 'Second in', null, null, null] });
        // And a new empty row waits under it.
        await expect(page.getByLabel('Name, New strat')).toHaveValue('');
    });

    test('Enter goes down a row, Esc puts the saved text back, and a wrong link is not saved', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        const strats = api.teams[0].stratbook.strats;

        await page.getByLabel('Lurker, Late A split').fill('Hold flank');
        await page.keyboard.press('Enter');
        await expect(page.getByLabel('Lurker, Fast B')).toBeFocused();
        await expect.poll(() => strats[0].positions[3]).toBe('Hold flank');

        await page.getByLabel('Entry, Late A split').fill('Oops');
        await page.keyboard.press('Escape');
        await expect(page.getByLabel('Entry, Late A split')).toHaveValue('Palace');

        await page.getByLabel('Link, Fast B').fill('javascript:alert(1)');
        await page.keyboard.press('Tab');
        await expect(page.getByRole('alert')).toContainText('Paste a full web address, starting with https://');
        await expect(page.getByText('Not everything is saved: Mirage T')).toBeVisible();
        expect(strats[1].link).toBeNull();
        await page.getByLabel('Link, Fast B').fill('https://youtu.be/xyz');
        await page.keyboard.press('Tab');
        await expect.poll(() => strats[1].link).toBe('https://youtu.be/xyz');
    });

    test('two people can change different cells of one strat, and choose when it is the same cell', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        const strats = api.teams[0].stratbook.strats;

        Object.assign(strats[0], { description: 'Fast instead.', version: 1 });
        await page.getByLabel('Entry, Late A split').fill('Palace, wait');
        await page.keyboard.press('Tab');
        await expect(page.getByLabel('Description, Late A split')).toHaveValue('Fast instead.');
        await expect.poll(() => strats[0].positions[0]).toBe('Palace, wait');
        expect(strats[0].description).toBe('Fast instead.');

        await page.getByLabel('Entry, Fast B').fill('Mine');
        Object.assign(strats[1], { positions: ['Theirs', null, null, null, null], version: 1 });
        await page.keyboard.press('Tab');
        await expect(page.getByRole('alert')).toContainText('Someone else changed Entry too.');
        await expect(page.getByLabel('Entry, Fast B')).toHaveValue('Mine');
        expect(strats[1].positions[0]).toBe('Theirs');
        await page.getByRole('button', { name: 'Keep mine' }).click();
        await expect.poll(() => strats[1].positions[0]).toBe('Mine');
    });

    test('leaving the page saves the cell being typed in', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook/cheat-sheet');
        await page.getByRole('link', { name: 'All strats' }).click();
        await pick(page, 'Mirage');
        await page.getByLabel('Entry, Fast B').fill('First in');
        await page.goBack();
        await expect.poll(() => api.teams[0].stratbook.strats[1].positions[0]).toBe('First in');
    });

    test('a strat is moved to another map in the form, and deleted', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByRole('button', { name: 'Open Fast B, 0 notes' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Edit' }).click();
        const edit = page.getByRole('dialog', { name: 'Edit Fast B' });
        // The form asks for the positions of the side it's on.
        await expect(edit.getByLabel(/^Lurker/)).toBeVisible();
        await edit.locator('label').filter({ hasText: /^CT$/ }).click();
        await expect(edit.getByLabel(/^B anchor/)).toBeVisible();
        await chooseOption(page, edit.getByLabel('Map'), 'Nuke');
        await edit.getByRole('button', { name: 'Save strat' }).click();
        await expect(page.getByRole('dialog', { name: 'Fast B' })).toContainText('Nuke · CT side · Pistol');
        await page.keyboard.press('Escape');

        await page.getByRole('button', { name: 'Delete Late A split' }).click();
        await page.getByRole('button', { name: 'Delete strat' }).click();
        await expect(page.getByText('No T strats on Mirage yet')).toBeVisible();
        expect(api.teams[0].stratbook.strats.map(s => s.name)).toEqual(['Fast B', 'Window hold', 'Banana take']);
    });

    test('a player reads strats, adds notes and deletes only their own', async ({ page, api }) => {
        withStrats(api, 'Player');
        await api.install(page);
        await page.goto('/stratbook');
        for (const name of ['Add strat', 'Positions', 'Round types']) await expect(page.getByRole('button', { name })).toHaveCount(0);

        await pick(page, 'Mirage');
        await page.getByRole('button', { name: 'Late A split', exact: true }).click();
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
        await positions.locator('label').filter({ hasText: 'CT side' }).click();
        await expect(positions.getByLabel('Position 2')).toHaveValue('B anchor');
        await positions.getByLabel('Position 3').fill('Connector');
        await positions.getByRole('button', { name: 'Save positions' }).click();
        await expect(page.getByRole('columnheader', { name: 'Rifler' })).toBeVisible();
        await expect(page.getByRole('columnheader', { name: 'Connector' })).toHaveCount(0);
        await pick(page, 'CT side');
        await expect(page.getByRole('columnheader', { name: 'Connector' })).toBeVisible();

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

    test('a manager assigns players to positions, one position on each side', async ({ page, api }) => {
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
        // The other side is separate.
        await positions.locator('label').filter({ hasText: 'CT side' }).click();
        await chooseOption(page, positions.getByLabel('Player 2'), 'kenji');
        await positions.getByRole('button', { name: 'Save positions' }).click();

        await expect(page.getByRole('columnheader', { name: 'AWP' })).toContainText('kenji');
        await expect(page.getByRole('columnheader', { name: 'Support' })).toContainText('mika');
        const { T, CT } = api.teams[0].stratbook.sides;
        expect(T.playerIds).toEqual([null, null, 'mika', null, 'kenji']);
        expect(CT.playerIds).toEqual([null, 'kenji', null, null, null]);

        await page.getByRole('button', { name: 'Open Late A split, 1 note' }).click();
        await expect(page.getByRole('dialog', { name: 'Late A split' }).getByText('kenji').first()).toBeVisible();
    });

    test('text that cannot be saved is still there after visiting another page', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Entry, New strat').fill('First in');
        await page.getByRole('link', { name: 'Cheat sheet' }).click();
        await expect(page.getByText("Something in the stratbook isn't saved yet.")).toBeVisible();
        await page.getByRole('link', { name: 'All strats' }).click();
        await expect(page.getByLabel('Entry, New strat')).toHaveValue('First in');
    });

    test('Add strat opens a new row while the last one is still being saved', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.route('**/stratbook/strats', async route => {
            await new Promise(resolve => setTimeout(resolve, 800));
            await route.fallback();
        });
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Name, New strat').fill('Ramp rush');
        await page.getByRole('button', { name: 'Add strat' }).click();
        await page.keyboard.type('Palace pop');
        await page.keyboard.press('Tab');
        await expect.poll(() => api.teams[0].stratbook.strats.slice(4).map(s => s.name)).toEqual(['Ramp rush', 'Palace pop']);
    });

    test('a new strat whose answer got lost is not added twice', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        const book = api.teams[0].stratbook;
        let lost = false;
        await page.route('**/stratbook/strats', async route => {
            if (lost) return route.fallback();
            lost = true;
            book.strats.push(strat(50, 'Ramp rush', { mapName: 'Mirage' }));
            return route.abort();
        });
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Name, New strat').fill('Ramp rush');
        await page.keyboard.press('Tab');
        await expect(page.getByRole('alert')).toContainText('Failed to save the strat.');
        await page.getByLabel('Entry, Ramp rush').fill('First in');
        await page.keyboard.press('Tab');
        await expect.poll(() => book.strats[4].positions[0]).toBe('First in');
        expect(book.strats).toHaveLength(5);
        await expect(page.getByLabel('Name, Ramp rush')).toHaveCount(1);
    });

    test('the form keeps line breaks and starts with what is typed in the table', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        const strats = api.teams[0].stratbook.strats;
        strats[1].positions = ['Smoke CT\nFlash ramp', null, null, null, null];
        let offline = true;
        await page.route('**/stratbook/strats/2', route => (offline ? route.abort() : route.fallback()));
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Second, Fast B').fill('Trade');
        await page.getByRole('button', { name: 'Open Fast B, 0 notes' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Edit' }).click();
        const edit = page.getByRole('dialog', { name: 'Edit Fast B' });
        await expect(edit.getByLabel(/^Entry/)).toHaveValue('Smoke CT\nFlash ramp');
        await expect(edit.getByLabel(/^Second/)).toHaveValue('Trade');
        offline = false;
        await edit.getByLabel(/^Second/).fill('Trade fast');
        await edit.getByRole('button', { name: 'Save strat' }).click();
        await expect(edit).toBeHidden();
        await page.keyboard.press('Escape');
        await expect(page.getByLabel('Second, Fast B')).toHaveValue('Trade fast');
        await expect(page.getByText('All changes saved')).toBeVisible();
        expect(strats[1].positions.slice(0, 2)).toEqual(['Smoke CT\nFlash ramp', 'Trade fast']);
    });

    test('Esc ends a conflict, but not while picking a suggestion', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        const entry = page.getByLabel('Entry, Fast B');
        await entry.fill('Mine');
        await entry.evaluate(el => el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', isComposing: true, bubbles: true, cancelable: true })));
        await expect(entry).toHaveValue('Mine');

        Object.assign(api.teams[0].stratbook.strats[1], { positions: ['Theirs', null, null, null, null], version: 1 });
        await entry.blur();
        await expect(page.getByRole('alert')).toContainText('Someone else changed Entry too.');
        await entry.press('Escape');
        await expect(entry).toHaveValue('Theirs');
        await expect(page.getByRole('alert')).toHaveCount(0);
        await expect(page.getByText('All changes saved')).toBeVisible();
    });

    test('an emptied new row takes the round type that is filtered on', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Name, New strat').fill('x');
        await page.keyboard.press('Escape');
        await chooseOption(page, page.getByRole('combobox', { name: 'Round type', exact: true }), 'Pistol');
        await page.getByLabel('Name, New strat').fill('Ramp rush');
        await page.keyboard.press('Tab');
        await expect.poll(() => api.teams[0].stratbook.strats[4]?.roundType).toBe('Pistol');
        await expect(page.getByLabel('Name, Ramp rush')).toBeVisible();
    });

    test('the cheat sheet waits for the last cell to be saved', async ({ page, api }) => {
        withStrats(api);
        api.teams[0].stratbook.sides.T.playerIds = ['me', null, null, null, null];
        await api.install(page);
        await page.route('**/stratbook/strats/2', async route => {
            await new Promise(resolve => setTimeout(resolve, 600));
            await route.fallback();
        });
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByLabel('Entry, Fast B').fill('New job');
        await page.getByRole('link', { name: 'Cheat sheet' }).click();
        await expect(page.getByRole('region', { name: 'Entry on Mirage, T side' })).toContainText('New job');
    });

    test('saving one side of the positions leaves the other side alone', async ({ page, api }) => {
        withStrats(api);
        await api.install(page);
        await page.goto('/stratbook');
        await page.getByRole('button', { name: 'Positions' }).click();
        const positions = page.getByRole('dialog', { name: 'Positions' });
        await positions.getByLabel('Position 2').fill('Rifler');
        api.teams[0].stratbook.sides.CT.names = ['Theirs', 'B anchor', 'Rotator', 'Support', 'AWP'];
        await positions.getByRole('button', { name: 'Save positions' }).click();
        await expect(positions).toBeHidden();
        expect(api.teams[0].stratbook.sides.T.names[1]).toBe('Rifler');
        expect(api.teams[0].stratbook.sides.CT.names[0]).toBe('Theirs');
    });

    test('opens on the first map with strats, and after that on the last one picked', async ({ page, api }) => {
        withStrats(api);
        const { strats } = api.teams[0].stratbook;
        for (const s of strats) s.mapName = 'Nuke';
        await api.install(page);
        await page.goto('/stratbook');
        await expect(page.getByRole('region', { name: 'Nuke T side strats' })).toBeVisible();
        await pick(page, 'Mirage');
        await page.reload();
        await expect(page.getByRole('region', { name: 'Mirage T side strats' })).toBeVisible();
    });

    test('another side starts at the top left of the table', async ({ page, api }) => {
        withStrats(api);
        await page.setViewportSize({ width: 1000, height: 700 });
        await api.install(page);
        await page.goto('/stratbook');
        await pick(page, 'Mirage');
        await page.getByRole('region', { name: 'Mirage T side strats' }).evaluate(el => el.scrollTo(300, 0));
        await pick(page, 'CT side');
        expect(await page.getByRole('region', { name: 'Mirage CT side strats' }).evaluate(el => el.scrollLeft)).toBe(0);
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
        await page.getByRole('button', { name: 'Open Fast B apps, 2 notes' }).click();
        const details = page.getByRole('dialog', { name: 'Fast B apps' });
        await expect(details.getByText('Can I keep the deagle for this one? Feels faster.')).toBeVisible();
        await details.getByLabel('Add a note').fill('Nice');
        await details.getByRole('button', { name: 'Add note' }).click();
        await expect(details.getByText('Nice', { exact: true })).toBeVisible();
    });
});
