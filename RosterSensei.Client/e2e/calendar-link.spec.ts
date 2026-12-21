import { test, expect } from './support/fixtures';

test.describe('calendar link on the account page', () => {
    test('makes a private link, makes a new one and turns it off', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        await page.getByRole('button', { name: 'Make my calendar link' }).click();

        const link = page.getByLabel('Your calendar link');
        await expect(page.getByText('Your calendar link is ready.')).toBeVisible();
        const first = await link.inputValue();
        expect(first).toMatch(/^http:\/\/localhost:\d+\/api\/calendar\/calendar-token-\d+\.ics$/);
        await expect(page.getByRole('link', { name: 'Open in calendar app' })).toHaveAttribute('href', first.replace(/^http:/, 'webcal:'));
        await expect(page.getByRole('link', { name: 'Add to Google Calendar' }))
            .toHaveAttribute('href', `https://calendar.google.com/calendar/r?cid=${encodeURIComponent(first.replace(/^http:/, 'webcal:'))}`);

        await page.getByRole('button', { name: 'Make a new link' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Make a new link' }).click();
        await expect(page.getByText('New calendar link made. The old one no longer works.')).toBeVisible();
        await expect(link).not.toHaveValue(first);

        await page.getByRole('button', { name: 'Turn off' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Turn off' }).click();
        await expect(page.getByText('Your calendar link is turned off.')).toBeVisible();
        await expect(page.getByRole('button', { name: 'Make my calendar link' })).toBeVisible();
        expect(api.calendarToken).toBeNull();
    });

    test('shows the link made earlier', async ({ page, api }) => {
        api.calendarToken = 'calendar-token-7';
        await api.install(page);
        await page.goto('/account');

        await expect(page.getByLabel('Your calendar link')).toHaveValue(/\/api\/calendar\/calendar-token-7\.ics$/);
    });
});
