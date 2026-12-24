import { test, expect } from './support/fixtures';

test('the privacy page links to the source code and to the licenses of everything the site uses', async ({ page, api }) => {
    await api.install(page);
    await page.goto('/privacy');
    await expect(page.getByRole('link', { name: 'its source code' })).toHaveAttribute('href', /^https:\/\/github\.com\//);
    await page.getByRole('link', { name: 'the licenses of the software and fonts it uses' }).click();
    await expect(page).toHaveURL(/\/third-party-notices\.txt$/);
    const notices = page.locator('body');
    for (const part of ['react (MIT)', 'tailwindcss (MIT)', 'ical.js (MPL-2.0)', 'Mozilla Public License', '@fontsource-variable/inter (OFL-1.1)', 'SIL OPEN FONT LICENSE'])
        await expect(notices).toContainText(part);

    const demoReader = await page.request.get('/demo-reader/licenses.txt');
    expect(await demoReader.text()).toContain('demoinfocs-golang');
});
