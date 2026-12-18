import { deflateRawSync } from 'node:zlib';
import type { Page } from '@playwright/test';
import { test, expect } from './support/fixtures';

// Wednesday 11 November 2026 in Sarajevo (UTC+1), the time zone the tests run in.
const NOW = new Date('2026-11-11T09:00:00Z');

const SARAJEVO = `BEGIN:VTIMEZONE
TZID:Europe/Sarajevo
BEGIN:DAYLIGHT
TZOFFSETFROM:+0100
TZOFFSETTO:+0200
TZNAME:CEST
DTSTART:19700329T020000
RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
END:DAYLIGHT
BEGIN:STANDARD
TZOFFSETFROM:+0200
TZOFFSETTO:+0100
TZNAME:CET
DTSTART:19701025T030000
RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
END:STANDARD
END:VTIMEZONE`;

const calendar = (name: string, events: string) => `BEGIN:VCALENDAR
PRODID:-//Google Inc//Google Calendar 70.9054//EN
VERSION:2.0
X-WR-CALNAME:${name}
X-WR-TIMEZONE:Europe/Sarajevo
${SARAJEVO}
${events}
END:VCALENDAR`.replace(/\n/g, '\r\n');

// A weekly pracc across the switch to winter time, with one week moved and one week cancelled.
const TEAM_CALENDAR = calendar('Team', `BEGIN:VEVENT
DTSTART;TZID=Europe/Sarajevo:20261019T200000
DTEND;TZID=Europe/Sarajevo:20261019T220000
RRULE:FREQ=WEEKLY;COUNT=5;BYDAY=MO
EXDATE;TZID=Europe/Sarajevo:20261102T200000
UID:pracc@google.com
SUMMARY:Pracc vs Tokyo
END:VEVENT
BEGIN:VEVENT
DTSTART;TZID=Europe/Sarajevo:20261110T190000
DTEND;TZID=Europe/Sarajevo:20261110T210000
RECURRENCE-ID;TZID=Europe/Sarajevo:20261109T200000
UID:pracc@google.com
SUMMARY:Pracc vs Tokyo (moved)
END:VEVENT
BEGIN:VEVENT
DTSTART:20261112T170000Z
DTEND:20261112T183000Z
UID:vod@google.com
SUMMARY:VOD review
DESCRIPTION:Watch <b>Mirage</b> CT side<br>Bring notes
LOCATION:Discord
END:VEVENT
BEGIN:VEVENT
DTSTART;VALUE=DATE:20261001
DTEND;VALUE=DATE:20261101
UID:long@google.com
SUMMARY:Season break
END:VEVENT`);

const PERSONAL_CALENDAR = calendar('Personal', `BEGIN:VEVENT
DTSTART:20261113T170000Z
DTEND:20261113T180000Z
UID:dentist@google.com
SUMMARY:Dentist
END:VEVENT`);

/** A zip like Google Calendar's export: one deflated .ics per calendar. The reader doesn't check CRCs. */
function zip(files: Record<string, string>) {
    const locals: Buffer[] = [];
    const centrals: Buffer[] = [];
    let offset = 0;
    for (const [name, text] of Object.entries(files)) {
        const data = Buffer.from(text);
        const packed = deflateRawSync(data);
        const fileName = Buffer.from(name);
        const local = Buffer.alloc(30);
        local.writeUInt32LE(0x04034b50, 0);
        local.writeUInt16LE(20, 4);
        local.writeUInt16LE(8, 8);
        local.writeUInt32LE(packed.length, 18);
        local.writeUInt32LE(data.length, 22);
        local.writeUInt16LE(fileName.length, 26);
        const central = Buffer.alloc(46);
        central.writeUInt32LE(0x02014b50, 0);
        central.writeUInt16LE(20, 4);
        central.writeUInt16LE(20, 6);
        central.writeUInt16LE(8, 10);
        central.writeUInt32LE(packed.length, 20);
        central.writeUInt32LE(data.length, 24);
        central.writeUInt16LE(fileName.length, 28);
        central.writeUInt32LE(offset, 42);
        locals.push(local, fileName, packed);
        centrals.push(central, fileName);
        offset += 30 + fileName.length + packed.length;
    }
    const directory = Buffer.concat(centrals);
    const end = Buffer.alloc(22);
    end.writeUInt32LE(0x06054b50, 0);
    end.writeUInt16LE(centrals.length / 2, 8);
    end.writeUInt16LE(centrals.length / 2, 10);
    end.writeUInt32LE(directory.length, 12);
    end.writeUInt32LE(offset, 16);
    return Buffer.concat([...locals, directory, end]);
}

async function openImport(page: Page) {
    await page.clock.setFixedTime(NOW);
    await page.goto('/calendar');
    await expect(page.locator('.rbc-calendar')).toBeVisible();
    await page.getByRole('button', { name: 'Import', exact: true }).click();
    return page.getByRole('dialog', { name: 'Import a calendar' });
}

async function openOneTimeImport(page: Page) {
    const dialog = await openImport(page);
    await dialog.getByRole('button', { name: /One-time import/ }).click();
    return dialog;
}

test.describe('calendar import', () => {
    test('a Google Calendar export is read, the picked calendar is copied, and a second import adds nothing twice', async ({ page, api }) => {
        await api.install(page);
        const dialog = await openOneTimeImport(page);
        const exportZip = zip({
            'Team_abc@group.calendar.google.com.ics': TEAM_CALENDAR,
            'me@gmail.com.ics': PERSONAL_CALENDAR,
        });

        await dialog.getByLabel('Calendar file').setInputFiles({ name: 'export.zip', mimeType: 'application/zip', buffer: exportZip });

        // Two calendars: nothing is ticked until one is picked.
        await expect(dialog.getByRole('checkbox', { name: /Team/ })).not.toBeChecked();
        await expect(dialog.getByRole('button', { name: 'Import events' })).toBeDisabled();
        await dialog.getByRole('checkbox', { name: /Team · 5 events/ }).check();
        await expect(dialog.getByText('1 event longer than 14 days will be left out.')).toBeVisible();
        await dialog.getByRole('button', { name: 'Import 5 events' }).click();

        await expect(dialog.getByText('Added 5 events under "Imported".')).toBeVisible();
        const [request] = api.requestsTo('POST', /^\/teams\/1\/events\/import$/);
        const sent = (request.body as { events: { sourceId: string; title: string; description: string | null; startTime: string; endTime: string }[] }).events;
        expect(sent.map(e => [e.title, e.startTime])).toEqual([
            // 20:00 in summer time is 18:00 UTC, in winter time 19:00 UTC.
            ['Pracc vs Tokyo', '2026-10-19T18:00:00.000Z'],
            ['Pracc vs Tokyo', '2026-10-26T19:00:00.000Z'],
            ['Pracc vs Tokyo (moved)', '2026-11-10T18:00:00.000Z'],
            ['VOD review', '2026-11-12T17:00:00.000Z'],
            ['Pracc vs Tokyo', '2026-11-16T19:00:00.000Z'],
        ]);
        expect(sent[2].sourceId).toBe('pracc@google.com|2026-11-09T19:00:00.000Z');
        expect(sent[3].description).toBe('Watch Mirage CT side\nBring notes\n\nLocation: Discord');

        await dialog.getByRole('button', { name: 'Done' }).click();
        await expect(page.getByRole('list', { name: 'Event types' }).getByText('Imported')).toBeVisible();
        await expect(page.locator('.rbc-calendar').getByText('VOD review')).toBeVisible();

        const again = await openOneTimeImport(page);
        await again.getByLabel('Calendar file').setInputFiles({ name: 'export.zip', mimeType: 'application/zip', buffer: exportZip });
        await again.getByRole('checkbox', { name: /Team/ }).check();
        await again.getByRole('checkbox', { name: /Personal/ }).check();
        await again.getByRole('button', { name: 'Import 6 events' }).click();
        await expect(again.getByText('Added 1 event under "Imported". 5 events were already on the calendar from an earlier import.')).toBeVisible();
    });

    test('a big calendar is sent in batches of 500', async ({ page, api }) => {
        await api.install(page);
        const dialog = await openOneTimeImport(page);
        const daily = calendar('Daily', `BEGIN:VEVENT
DTSTART:20250101T170000Z
DTEND:20250101T180000Z
RRULE:FREQ=DAILY;COUNT=600
UID:daily@google.com
SUMMARY:Aim training
END:VEVENT`);

        await dialog.getByLabel('Calendar file').setInputFiles({ name: 'daily.ics', mimeType: 'text/calendar', buffer: Buffer.from(daily) });
        await dialog.getByRole('button', { name: 'Import 600 events' }).click();

        await expect(dialog.getByText('Added 600 events under "Imported".')).toBeVisible();
        expect(api.requestsTo('POST', /^\/teams\/1\/events\/import$/).map(r => (r.body as { events: unknown[] }).events.length)).toEqual([500, 100]);
    });

    test('a file that is not a calendar says so', async ({ page, api }) => {
        await api.install(page);
        const dialog = await openOneTimeImport(page);

        await dialog.getByLabel('Calendar file').setInputFiles({ name: 'notes.ics', mimeType: 'text/calendar', buffer: Buffer.from('hello there') });

        await expect(dialog.getByRole('alert')).toContainText("isn't a calendar file");
        await expect(dialog.getByRole('button', { name: 'Choose calendar file' })).toBeVisible();
    });

    test('a Pracc calendar is linked to keep in sync, its events are read-only, and unlinking can keep them', async ({ page, api }) => {
        const link = 'https://pracc.example.com/api/matches/abc/calendar.ics';
        api.linkedCalendars.set(link, [{ title: 'Scrim vs Tokyo Ronin', startTime: '2026-11-12T18:00:00Z', endTime: '2026-11-12T20:00:00Z' }]);
        await api.install(page);
        const dialog = await openImport(page);

        await dialog.getByRole('button', { name: /Keep in sync/ }).click();
        const form = page.getByRole('dialog', { name: 'Keep a calendar in sync' });
        await form.getByLabel(/^Calendar link/).fill(link);
        await form.getByRole('checkbox', { name: /Also add each upcoming event as a scrim/ }).check();
        await form.getByRole('button', { name: 'Link calendar' }).click();

        // Back on the first screen, with the link listed.
        await expect(dialog.getByRole('heading', { name: 'Linked calendars' })).toBeVisible();
        await expect(dialog.getByText('pracc.example.com')).toBeVisible();
        await expect(dialog.getByText(/no upcoming events/)).toHaveCount(0);
        const [request] = api.requestsTo('POST', /^\/teams\/1\/calendar-feeds$/);
        expect(request.body).toMatchObject({ url: link, name: 'Linked calendar', eventTypeId: 1, createMatches: true, timeZone: 'Europe/Sarajevo' });

        await dialog.getByRole('button', { name: 'Done' }).click();
        await page.locator('.rbc-calendar').getByText('Scrim vs Tokyo Ronin').click();
        const event = page.getByRole('dialog', { name: 'Event' });
        await expect(event.getByText(/comes from the linked calendar Linked calendar/)).toBeVisible();
        await expect(event.getByRole('button', { name: 'Delete' })).toHaveCount(0);
        await page.keyboard.press('Escape');
        await expect(event).toBeHidden();

        const again = await openImport(page);
        await again.getByRole('button', { name: 'Unlink Linked calendar' }).click();
        const confirm = page.getByRole('dialog', { name: 'Unlink Linked calendar?' });
        await confirm.getByRole('button', { name: 'Unlink' }).click();
        await expect(confirm).toBeHidden();
        expect(api.requestsTo('DELETE', /calendar-feeds\/\d+\?keepEvents=true$/)).toHaveLength(1);
    });

    test('a linked calendar with nothing coming up says so, and why for Pracc', async ({ page, api }) => {
        api.linkedCalendars.set('https://pracc.com/api/matches/abc/calendar.ics', []);
        api.linkedCalendars.set('https://calendar.example.com/team.ics', []);
        await api.install(page);
        const dialog = await openImport(page);

        for (const link of api.linkedCalendars.keys()) {
            await dialog.getByRole('button', { name: /Keep in sync/ }).click();
            const form = page.getByRole('dialog', { name: 'Keep a calendar in sync' });
            await expect(form.getByText(/It only holds upcoming matches/)).toBeVisible();
            await form.getByLabel(/^Calendar link/).fill(link);
            await form.getByRole('button', { name: 'Link calendar' }).click();
            await expect(form).toBeHidden();
        }

        const pracc = dialog.getByRole('listitem').filter({ hasText: 'pracc.com' });
        await expect(pracc).toContainText('This calendar has no upcoming events right now. Pracc only shares upcoming matches');
        const other = dialog.getByRole('listitem').filter({ hasText: 'calendar.example.com' });
        await expect(other).toContainText('This calendar has no upcoming events right now.');
        await expect(other).not.toContainText('Pracc only');
    });

    test('the calendar asks for a sync of linked calendars when it opens', async ({ page, api }) => {
        await api.install(page);
        await page.clock.setFixedTime(NOW);
        await page.goto('/calendar');
        await expect(page.locator('.rbc-calendar')).toBeVisible();
        await expect.poll(() => api.requestsTo('POST', /^\/teams\/1\/calendar-feeds\/sync$/).length).toBeGreaterThan(0);
    });
});
