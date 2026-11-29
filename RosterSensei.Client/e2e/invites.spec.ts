import { test, expect } from './support/fixtures';
import { team } from './support/mock-api';

test.describe('pending invites on the roster', () => {
    test('a sent invite is listed with its expiry and can be canceled', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/team');
        await expect(page.getByRole('table', { name: 'Members of Tokyo Ronin' })).toBeVisible();
        await expect(page.getByRole('heading', { name: 'Pending invites' })).toHaveCount(0);

        await page.getByRole('button', { name: 'Invite player' }).click();
        const dialog = page.getByRole('dialog', { name: 'Invite player' });
        await dialog.getByLabel('Email address').fill('new@example.com');
        await dialog.getByRole('button', { name: 'Send invite' }).click();
        await expect(dialog).toBeHidden();

        await expect(page.getByRole('heading', { name: 'Pending invites' })).toBeVisible();
        await expect(page.getByText('new@example.com', { exact: true })).toBeVisible();
        await expect(page.getByText(/Expires in (2|3) days/)).toBeVisible();

        await page.getByRole('button', { name: 'Cancel invite to new@example.com' }).click();
        await expect(page.getByText('Canceled the invite to new@example.com.')).toBeVisible();
        await expect(page.getByRole('heading', { name: 'Pending invites' })).toHaveCount(0);
        expect(api.requestsTo('DELETE', /^\/Teams\/1\/invites\/\d+$/)).toHaveLength(1);
    });

    test('an invite answered in the meantime shows an error and leaves the list', async ({ page, api }) => {
        api.teamInvites[1] = [{
            inviteId: 5, email: 'gone@example.com', username: 'gone', senderUsername: 'sensei',
            createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 3_600_000 * 5).toISOString(),
        }];
        api.on('DELETE', /^\/Teams\/1\/invites\/5$/, () => {
            api.teamInvites[1] = [];
            return { status: 404, json: { message: 'This invite was already answered or canceled.' } };
        });
        await api.install(page);
        await page.goto('/team');

        await expect(page.getByText('Expires in 4 hours')).toBeVisible();
        await page.getByRole('button', { name: 'Cancel invite to gone@example.com' }).click();
        await expect(page.getByText('This invite was already answered or canceled.')).toBeVisible();
        await expect(page.getByText('gone@example.com', { exact: true })).toHaveCount(0);
    });

    test('Players never ask for the team invites', async ({ page, api }) => {
        api.teams = [team(1, 'Tokyo Ronin', 'Player', false)];
        await api.install(page);
        await page.goto('/team');
        await expect(page.getByRole('table', { name: 'Members of Tokyo Ronin' })).toBeVisible();

        await expect(page.getByRole('heading', { name: 'Pending invites' })).toHaveCount(0);
        expect(api.requestsTo('GET', /^\/Teams\/1\/invites$/)).toHaveLength(0);
    });
});
