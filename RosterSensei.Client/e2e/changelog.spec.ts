import { expect, test } from './support/fixtures';
import { team } from './support/mock-api';
import { APP_VERSION, UNRELEASED, VERSION_LABEL } from '../src/lib/changelog';

test.describe('changelog', () => {
    test('greets with what is new once per version', async ({ page, api }) => {
        api.teams = [team(1, 'Sensei Five')];
        await api.install(page, { showWhatsNew: true });
        await page.goto('/dashboard');

        const popup = page.getByRole('dialog', { name: `What's new in ${VERSION_LABEL}` });
        await expect(popup).toBeVisible();
        await popup.getByRole('button', { name: 'Got it' }).click();
        await expect(popup).toBeHidden();
        expect(await page.evaluate(() => localStorage.getItem('rs-seen-version'))).toBe(APP_VERSION);

        await page.reload();
        await expect(page.getByRole('heading', { level: 1, name: 'Dashboard' })).toBeVisible();
        await expect(popup).toBeHidden();
    });

    test('a version seen before shows the popup again', async ({ page, api }) => {
        api.teams = [team(1, 'Sensei Five')];
        await page.addInitScript(() => localStorage.setItem('rs-seen-version', '0.0.1'));
        await api.install(page, { showWhatsNew: true });
        await page.goto('/dashboard');

        const popup = page.getByRole('dialog', { name: `What's new in ${VERSION_LABEL}` });
        await expect(popup).toBeVisible();
        await popup.getByRole('button', { name: 'See the changelog' }).click();
        await expect(page).toHaveURL(/\/changelog$/);
        await expect(page.getByRole('heading', { level: 1, name: 'Changelog' })).toBeVisible();
        await expect(page.getByRole('heading', { level: 2, name: APP_VERSION })).toBeVisible();
        await expect(popup).toBeHidden();
    });

    test('the sidebar opens the changelog and shows the version', async ({ page, api }) => {
        api.teams = [team(1, 'Sensei Five')];
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByText(`Version ${VERSION_LABEL}`)).toBeVisible();
        await page.getByRole('link', { name: 'Changelog' }).click();
        await expect(page.getByRole('heading', { level: 1, name: 'Changelog' })).toBeVisible();
    });

    test('opening the changelog first counts as seen', async ({ page, api }) => {
        api.teams = [team(1, 'Sensei Five')];
        await api.install(page, { showWhatsNew: true });
        await page.goto('/changelog');
        await expect(page.getByRole('heading', { level: 1, name: 'Changelog' })).toBeVisible();
        await expect(page.getByRole('dialog')).toBeHidden();

        await page.getByRole('link', { name: 'Dashboard' }).first().click();
        await expect(page.getByRole('heading', { level: 1, name: 'Dashboard' })).toBeVisible();
        await expect(page.getByRole('dialog')).toBeHidden();
    });

    test('changes that are not released yet stay out of sight', async ({ page, api }) => {
        api.teams = [team(1, 'Sensei Five')];
        await api.install(page, { showWhatsNew: true });
        await page.goto('/changelog');

        await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
        await expect(page.getByText(APP_VERSION).first()).toBeVisible();
        for (const item of UNRELEASED.flatMap(g => g.items)) await expect(page.getByText(item, { exact: true })).toHaveCount(0);
    });
});
