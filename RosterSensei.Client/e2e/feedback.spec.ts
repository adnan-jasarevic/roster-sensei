import { test, expect } from './support/fixtures';

// The feedback form in the top bar, and the inbox only the admin can open. The API decides who the
// admin is: 204 from GET /feedback/admin, 404 for everyone else.
test.describe('Feedback', () => {
    test('sends a message with the page it came from', async ({ page, api }) => {
        api.on('POST', /^\/feedback$/, () => ({ json: { message: 'Thanks for the feedback!' } }));
        await api.install(page);
        await page.goto('/calendar');

        await page.getByRole('button', { name: 'Send feedback' }).click();
        const dialog = page.getByRole('dialog', { name: 'Send feedback' });
        await expect(dialog.getByRole('button', { name: 'Send' })).toBeDisabled();

        await dialog.getByLabel('Your feedback').fill('  Drag to move events is great  ');
        await expect(dialog.getByText('32/1000')).toBeVisible();
        await expect(dialog.getByRole('link', { name: 'Open the feedback inbox' })).toHaveCount(0);
        await dialog.getByRole('button', { name: 'Send' }).click();

        await expect(page.getByText('Thanks for the feedback!')).toBeVisible();
        await expect(dialog).toBeHidden();
        const [request] = api.requestsTo('POST', /^\/feedback$/);
        expect(request.body).toEqual({ message: 'Drag to move events is great', page: '/calendar' });
    });

    test('shows the error and keeps the message when sending fails', async ({ page, api }) => {
        api.on('POST', /^\/feedback$/, () => ({ status: 400, json: { message: "You've sent a lot of feedback today. Please try again tomorrow." } }));
        await api.install(page);
        await page.goto('/dashboard');

        await page.getByRole('button', { name: 'Send feedback' }).click();
        const dialog = page.getByRole('dialog', { name: 'Send feedback' });
        await dialog.getByLabel('Your feedback').fill('One more idea');
        await dialog.getByRole('button', { name: 'Send' }).click();

        await expect(dialog.getByText("You've sent a lot of feedback today.")).toBeVisible();
        await expect(dialog.getByLabel('Your feedback')).toHaveValue('One more idea');
    });

    test('on a phone the form is on the Account page instead of the top bar', async ({ page, api }) => {
        api.on('POST', /^\/feedback$/, () => ({ json: { message: 'Thanks for the feedback!' } }));
        await page.setViewportSize({ width: 360, height: 740 });
        await api.install(page);
        await page.goto('/account');

        const main = page.getByRole('main');
        await expect(page.getByRole('banner').getByRole('button', { name: 'Send feedback' })).toBeHidden();
        await main.getByRole('button', { name: 'Send feedback' }).click();
        const dialog = page.getByRole('dialog', { name: 'Send feedback' });
        await dialog.getByLabel('Your feedback').fill('Works on my phone');
        await dialog.getByRole('button', { name: 'Send' }).click();

        await expect(page.getByText('Thanks for the feedback!')).toBeVisible();
        const [request] = api.requestsTo('POST', /^\/feedback$/);
        expect(request.body).toEqual({ message: 'Works on my phone', page: '/account' });
    });

    test('sends everyone but the admin from the inbox back to the dashboard', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/feedback');
        await expect(page).toHaveURL(/\/dashboard$/);
    });

    test('lets the admin open the inbox and delete a message', async ({ page, api }) => {
        let items = [
            { id: 2, message: 'Please add a dark map icon set', page: '/map-pool', createdAt: '2026-12-10T15:00:00Z', username: 'bob', steamName: 'b0b', steamId: '76561198000000002' },
            { id: 1, message: 'Love it', page: null, createdAt: '2026-12-09T15:00:00Z', username: 'alice', steamName: null, steamId: null },
        ];
        api.on('GET', /^\/feedback\/admin$/, () => ({ status: 204 }));
        api.on('GET', /^\/feedback\/inbox$/, () => ({ json: items }));
        api.on('DELETE', /^\/feedback\/2$/, () => {
            items = items.filter(i => i.id !== 2);
            return { json: { message: 'Feedback deleted.' } };
        });
        await api.install(page);
        await page.goto('/dashboard');

        await page.getByRole('button', { name: 'Send feedback' }).click();
        await page.getByRole('dialog', { name: 'Send feedback' }).getByRole('link', { name: 'Open the feedback inbox' }).click();

        await expect(page.getByRole('heading', { level: 1, name: 'Feedback' })).toBeVisible();
        const list = page.getByRole('listitem');
        await expect(list).toHaveCount(2);
        await expect(list.first()).toContainText('b0b (bob)');
        await expect(list.first()).toContainText('/map-pool');

        await list.first().getByRole('button', { name: 'Delete feedback' }).click();
        await page.getByRole('dialog', { name: 'Delete this feedback?' }).getByRole('button', { name: 'Delete' }).click();
        await expect(list).toHaveCount(1);
        await expect(list.first()).toContainText('Love it');
    });
});
