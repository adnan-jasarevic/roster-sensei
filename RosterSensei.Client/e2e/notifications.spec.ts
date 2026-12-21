import type { Page } from '@playwright/test';
import { test, expect } from './support/fixtures';
import { ME, finishedMatch, freeDay, member, team, type MockApi } from './support/mock-api';
import type { AppNotification } from '../src/types';

// Wednesday 11 November 2026, 10:00 in Sarajevo. That week runs Monday 9 to Sunday 15.
const NOW = new Date('2026-11-11T09:00:00Z');

function reminder(id: number, teamId: number, teamName: string, weekStart: string, extra: Partial<AppNotification> = {}): AppNotification {
    return { id, type: 'AvailabilityReminder', teamId, teamName, data: { weekStart }, createdAt: '2026-11-11T08:00:00Z', readAt: null, ...extra };
}

function twoTeams(api: MockApi) {
    api.teams = [
        team(1, 'Tokyo Ronin'),
        team(2, 'Osaka Oni', 'Player', false, { members: [member('oni-captain', 'Captain', { isOwner: true }), member(ME.id, 'Player', { username: ME.username })] }),
    ];
}

async function openBell(page: Page) {
    await page.getByRole('button', { name: /^Notifications/ }).click();
    const dialog = page.getByRole('dialog', { name: 'Notifications' });
    await expect(dialog).toBeVisible();
    return dialog;
}

test.describe('notification bell', () => {
    test.beforeEach(async ({ page }) => {
        await page.clock.setFixedTime(NOW);
    });

    test('lists reminders with one count for the unread ones', async ({ page, api }) => {
        twoTeams(api);
        api.notifications = [
            { ...reminder(1, 2, 'Osaka Oni', '2026-11-16'), type: 'AvailabilityNudge', data: { weekStart: '2026-11-16', sentBy: 'oni-captain' } },
            reminder(2, 1, 'Tokyo Ronin', '2026-11-09', { readAt: '2026-11-11T08:30:00Z' }),
            // A type this version doesn't know yet stays out of the bell and the count.
            { ...reminder(3, 1, 'Tokyo Ronin', '2026-11-09'), type: 'SomethingNew' },
        ];
        await api.install(page);
        await page.goto('/dashboard');

        const bell = page.getByRole('button', { name: 'Notifications, 1 new' });
        await expect(bell).toBeVisible();
        const dialog = await openBell(page);

        await expect(dialog.getByRole('heading', { name: 'Team invites' })).toHaveCount(0);
        const reminders = dialog.getByRole('region', { name: 'Updates' });
        await expect(reminders.getByRole('listitem')).toHaveCount(2);
        await expect(reminders.getByRole('button', { name: /oni-captain asked you to fill in when you can play in the week of 16 November\..*Unread/ })).toBeVisible();
        await expect(reminders.getByRole('button', { name: /^Fill in when you can play in the week of 9 November\./ })).toBeVisible();
    });

    test('opening a reminder marks it read and opens that week of the team it is about', async ({ page, api }) => {
        twoTeams(api);
        api.notifications = [{ ...reminder(1, 2, 'Osaka Oni', '2026-11-16'), type: 'AvailabilityNudge', data: { weekStart: '2026-11-16', sentBy: 'oni-captain' } }];
        await api.install(page);
        await page.goto('/dashboard');

        const dialog = await openBell(page);
        await dialog.getByRole('button', { name: /asked you to fill in/ }).click();

        await expect(page).toHaveURL(/\/availability\?week=2026-11-16$/);
        await expect(dialog).toBeHidden();
        await expect(page.getByRole('radio', { name: 'My availability' })).toBeChecked();
        await expect(page.getByRole('radio', { name: 'Specific week' })).toBeChecked();
        await expect(page.getByRole('heading', { name: '16 Nov – 22 Nov 2026' })).toBeVisible();
        await expect(page.getByRole('banner').getByLabel('Team', { exact: true })).toContainText('Osaka Oni');
        await expect.poll(() => api.requestsTo('POST', /^\/notifications\/1\/read$/).length).toBe(1);
        await expect(page.getByRole('button', { name: 'Notifications', exact: true })).toBeVisible();
    });

    test('mark all as read clears the count', async ({ page, api }) => {
        api.notifications = [reminder(1, 1, 'Tokyo Ronin', '2026-11-16'), reminder(2, 1, 'Tokyo Ronin', '2026-11-09')];
        await api.install(page);
        await page.goto('/dashboard');

        const dialog = await openBell(page);
        await dialog.getByRole('button', { name: 'Mark all as read' }).click();

        await expect(dialog.getByRole('button', { name: 'Mark all as read' })).toHaveCount(0);
        await expect(dialog.getByText('Unread')).toHaveCount(0);
        await expect.poll(() => api.requestsTo('POST', /^\/notifications\/read-all$/).length).toBe(1);
        await dialog.getByRole('button', { name: 'Close' }).click();
        await expect(page.getByRole('button', { name: 'Notifications', exact: true })).toBeFocused();
    });

    test('a reminder can be dismissed', async ({ page, api }) => {
        api.notifications = [reminder(5, 1, 'Tokyo Ronin', '2026-11-16')];
        await api.install(page);
        await page.goto('/dashboard');

        const dialog = await openBell(page);
        const dismiss = dialog.getByRole('button', { name: 'Dismiss' });
        await expect(dismiss).toHaveAccessibleDescription('Fill in when you can play in the week of 16 November.');
        await dismiss.click();

        await expect(dialog.getByText("You're all caught up")).toBeVisible();
        await expect.poll(() => api.requestsTo('DELETE', /^\/notifications\/5$/).length).toBe(1);
    });
});

test.describe('schedule notifications', () => {
    test.beforeEach(async ({ page }) => {
        await page.clock.setFixedTime(NOW);
    });

    function notice(id: number, type: string, data: Record<string, string>): AppNotification {
        return { id, type, teamId: 1, teamName: 'Tokyo Ronin', data: { by: 'mika', ...data }, createdAt: '2026-11-11T08:00:00Z', readAt: null };
    }

    const scrim = { matchId: '7', opponent: 'Osaka Oni', matchType: 'Scrim', date: '2026-11-13T18:00:00Z' };

    test('words each kind and leaves out ones it cannot read', async ({ page, api }) => {
        api.notifications = [
            notice(1, 'MatchScheduled', scrim),
            notice(2, 'MatchMoved', { ...scrim, matchType: 'Official', previousDate: '2026-11-12T18:00:00Z' }),
            notice(3, 'MatchCancelled', scrim),
            notice(4, 'MatchResult', { ...scrim, score: '2 - 1', outcome: 'Win' }),
            notice(5, 'LineupAdded', scrim),
            notice(6, 'EventScheduled', { eventId: '3', title: 'Practice', start: '2026-11-14T17:00:00Z', end: '2026-11-14T19:00:00Z' }),
            notice(7, 'EventMoved', { eventId: '3', title: 'Practice', start: '2026-11-15T17:00:00Z', end: '2026-11-15T19:00:00Z' }),
            notice(8, 'EventCancelled', { eventId: '3', title: 'Practice', start: '2026-11-15T17:00:00Z', end: '2026-11-15T19:00:00Z' }),
            // Missing the match it is about.
            notice(9, 'MatchScheduled', { opponent: 'Broken', date: '2026-11-13T18:00:00Z' }),
        ];
        await api.install(page);
        await page.goto('/dashboard');

        await expect(page.getByRole('button', { name: 'Notifications, 8 new' })).toBeVisible();
        const dialog = await openBell(page);
        const updates = dialog.getByRole('region', { name: 'Updates' });
        await expect(updates.getByRole('listitem')).toHaveCount(8);
        for (const text of [
            'mika scheduled a scrim against Osaka Oni for Fri 13 Nov, 19:00.',
            'mika moved the official match against Osaka Oni to Fri 13 Nov, 19:00.',
            'mika cancelled the scrim against Osaka Oni on Fri 13 Nov, 19:00.',
            'You won the scrim against Osaka Oni, 2 - 1.',
            'mika put you in the lineup for the scrim against Osaka Oni on Fri 13 Nov, 19:00.',
            'mika planned Practice for Sat 14 Nov, 18:00.',
            'mika moved Practice to Sun 15 Nov, 18:00.',
            'mika cancelled Practice on Sun 15 Nov, 18:00.',
        ]) {
            await expect(updates.getByText(text, { exact: true })).toBeVisible();
        }
        await expect(updates.getByText(/Broken/)).toHaveCount(0);
    });

    test('a match notification opens that match', async ({ page, api }) => {
        api.teams[0].matches = [finishedMatch(7, 'Osaka Oni', 2, 1, '2026-11-10T18:00:00Z')];
        api.notifications = [notice(1, 'MatchResult', { ...scrim, date: '2026-11-10T18:00:00Z', score: '2 - 1', outcome: 'Win' })];
        await api.install(page);
        await page.goto('/dashboard');

        const dialog = await openBell(page);
        await dialog.getByRole('button', { name: /You won the scrim/ }).click();

        await expect(page).toHaveURL(/\/matches\?match=7$/);
        await expect(page.getByRole('dialog', { name: 'vs Osaka Oni' })).toBeVisible();
    });

    test('an event notification opens the calendar on its day', async ({ page, api }) => {
        api.notifications = [notice(1, 'EventMoved', { eventId: '3', title: 'Practice', start: '2026-12-15T17:00:00Z', end: '2026-12-15T19:00:00Z' })];
        await api.install(page);
        await page.goto('/dashboard');

        const dialog = await openBell(page);
        await dialog.getByRole('button', { name: /moved Practice/ }).click();

        await expect(page).toHaveURL(/\/calendar\?date=2026-12-15$/);
        await expect(page.getByText('December 2026')).toBeVisible();
    });
});

test.describe('notification settings', () => {
    test('everything starts on and each switch saves on its own', async ({ page, api }) => {
        await api.install(page);
        await page.goto('/account');

        const card = page.getByRole('group', { name: 'Notifications you get' });
        const results = card.getByRole('switch', { name: /^Results/ });
        await expect(card.getByRole('switch')).toHaveCount(5);
        for (const toggle of await card.getByRole('switch').all()) await expect(toggle).toBeChecked();

        // Click the row, like a user would: the checkbox itself is visually hidden.
        await card.locator('label', { hasText: /^Results/ }).click();

        await expect(page.getByText('Notifications turned off.')).toBeVisible();
        await expect(results).not.toBeChecked();
        await expect.poll(() => api.requestsTo('PUT', /^\/notifications\/settings$/).length).toBe(1);
        expect(api.notificationSettings).toEqual({ availabilityReminders: true, newSchedule: true, scheduleChanges: true, results: false, lineups: true });
    });

    test('a failed save puts the switch back and says why', async ({ page, api }) => {
        api.fail('PUT', /^\/notifications\/settings$/, 500, 'Something went wrong.');
        await api.install(page);
        await page.goto('/account');

        const reminders = page.getByRole('switch', { name: /^Availability reminders/ });
        await page.locator('label', { hasText: /^Availability reminders/ }).click();

        await expect(page.getByRole('group', { name: 'Notifications you get' }).getByRole('alert')).toBeVisible();
        await expect(reminders).toBeChecked();
    });
});

test.describe('reminding players from the Availability page', () => {
    test.beforeEach(async ({ page }) => {
        await page.clock.setFixedTime(NOW);
    });

    // Someone who has filled in their own week lands on the Team view.
    async function openTeamView(page: Page, api: MockApi) {
        api.myAvailability = { ...api.myAvailability, timeZone: 'Europe/Sarajevo', weekly: [freeDay('19:00', '21:00'), ...api.myAvailability.weekly.slice(1)] };
        await api.install(page);
        await page.goto('/availability');
        await expect(page.getByRole('grid', { name: /^Team availability/ })).toBeVisible();
    }

    test('a manager reminds the players missing the shown week, once', async ({ page, api }) => {
        await openTeamView(page, api);

        const remind = page.getByRole('region', { name: 'Remind players' });
        await expect(remind).toContainText("2 players haven't filled in this week.");
        await expect(remind).toContainText('kenji and mika');
        await remind.getByRole('button', { name: 'Remind players' }).click();

        await expect(page.getByText('Reminded 2 players.')).toBeVisible();
        const [request] = api.requestsTo('POST', /^\/teams\/1\/availability\/reminders$/);
        expect(request.body).toEqual({ weekStart: '2026-11-09' });
        await expect(remind).toContainText('Last reminded by sensei on');
        const button = remind.getByRole('button', { name: 'Remind players' });
        await expect(button).toBeDisabled();
        await expect(button).toHaveAccessibleDescription(/You can remind them again from/);
    });

    test('a manager who is the only one missing has nobody to remind', async ({ page, api }) => {
        api.teams[0].availability = [{ start: '2026-11-10T17:00:00Z', userIds: ['kenji', 'mika'] }];
        api.myAvailability = { ...api.myAvailability, weekly: api.myAvailability.weekly.map(() => '0'.repeat(48)), overrides: [] };
        await api.install(page);
        await page.goto('/availability');
        await page.getByRole('radio', { name: 'Team', exact: true }).check({ force: true });

        const remind = page.getByRole('region', { name: 'Remind players' });
        await expect(remind).toContainText("You're the only player who hasn't filled in this week.");
        await expect(remind.getByRole('button', { name: 'Remind players' })).toBeDisabled();
    });

    test('shows the reminder for the week that is shown', async ({ page, api }) => {
        api.availabilityNudges.set('1:2026-11-16', { sentAt: new Date().toISOString(), sentBy: 'mika' });
        await openTeamView(page, api);

        const remind = page.getByRole('region', { name: 'Remind players' });
        await expect(remind.getByRole('button', { name: 'Remind players' })).toBeEnabled();
        await page.getByRole('button', { name: 'Next week' }).click();

        await expect(remind).toContainText('Last reminded by mika on');
        await expect(remind.getByRole('button', { name: 'Remind players' })).toBeDisabled();
        await expect.poll(() => api.requestsTo('GET', /^\/teams\/1\/availability\/reminders\?weekStart=2026-11-16$/).length).toBe(1);
    });

    test('players do not see it', async ({ page, api }) => {
        api.teams = [team(1, 'Tokyo Ronin', 'Player', false)];
        await openTeamView(page, api);

        await expect(page.getByRole('region', { name: 'Remind players' })).toHaveCount(0);
        expect(api.requestsTo('GET', /^\/teams\/1\/availability\/reminders/)).toHaveLength(0);
    });

    test('a failed reminder shows why', async ({ page, api }) => {
        api.fail('POST', /^\/teams\/1\/availability\/reminders$/, 400, 'Every player has filled in this week.');
        await openTeamView(page, api);

        await page.getByRole('button', { name: 'Remind players' }).click();

        await expect(page.getByRole('region', { name: 'Remind players' }).getByText('Every player has filled in this week.')).toBeVisible();
    });
});
