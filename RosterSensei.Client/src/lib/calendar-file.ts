import ICAL from 'ical.js';
import { MAX_CALENDAR_FILE_BYTES, type CalendarFileCalendar, type CalendarFileEvent } from './calendar-file-shared';

// Reads calendar files (.ics, or the .zip Google Calendar's export gives) into plain events the API can save.
// Runs in a worker (calendar-file.worker.ts) so a big calendar doesn't freeze the page.

/** Same limits as an event added by hand. */
export const MAX_TITLE_LENGTH = 100;
export const MAX_DESCRIPTION_LENGTH = 1000;
const MAX_EVENT_MS = 14 * 24 * 60 * 60 * 1000;

const MAX_UNPACKED_BYTES = 100 * 1024 * 1024;

/** A repeating event with no end is copied up to this far ahead. */
const REPEAT_HORIZON_MS = 365 * 24 * 60 * 60 * 1000;
/** Stops a rule like "every minute, forever" from running away. */
const MAX_OCCURRENCES_PER_SERIES = 5000;

/** An event with no end, or one that ends when it starts, gets this long a slot. */
const DEFAULT_EVENT_MS = 60 * 60 * 1000;

export class CalendarFileError extends Error {
    constructor(message: string) {
        super(message);
        this.name = 'CalendarFileError';
    }
}

export interface NamedText {
    name: string;
    text: string;
}

/** The .ics files in a file the person picked: the file itself, or every .ics inside a zip. */
export async function calendarTexts(file: Blob, fileName: string): Promise<NamedText[]> {
    if (file.size > MAX_CALENDAR_FILE_BYTES) throw new CalendarFileError('This file is bigger than 25 MB.');
    const head = new Uint8Array(await file.slice(0, 4).arrayBuffer());
    const isZip = head[0] === 0x50 && head[1] === 0x4b && head[2] === 0x03 && head[3] === 0x04;
    if (!isZip) return [{ name: fileName, text: await file.text() }];

    const texts = await unzipCalendars(await file.arrayBuffer());
    if (texts.length === 0) throw new CalendarFileError('There is no .ics calendar file inside this zip.');
    return texts;
}

/** Reads every calendar in the texts. A text that isn't a calendar fails the whole read with a clear message. */
export function readCalendars(texts: NamedText[], now = new Date()): CalendarFileCalendar[] {
    return texts.map(t => readCalendar(t, now));
}

function readCalendar({ name, text }: NamedText, now: Date): CalendarFileCalendar {
    let root: ICAL.Component;
    try {
        root = new ICAL.Component(ICAL.parse(text));
    } catch {
        throw new CalendarFileError(`${displayFileName(name)} isn't a calendar file that can be read.`);
    }
    // A file can hold one VCALENDAR or, after some exports, several.
    const calendars = root.name === 'vcalendar' ? [root] : root.getAllSubcomponents('vcalendar');
    if (calendars.length === 0) throw new CalendarFileError(`${displayFileName(name)} isn't a calendar file.`);

    const result: CalendarFileCalendar = {
        name: String(calendars[0].getFirstPropertyValue('x-wr-calname') ?? '').trim() || displayFileName(name),
        events: [],
        tooLong: 0,
        cancelled: 0,
    };
    const horizon = now.getTime() + REPEAT_HORIZON_MS;
    const seen = new Set<string>();

    for (const calendar of calendars) {
        for (const zone of calendar.getAllSubcomponents('vtimezone')) {
            const tzid = zone.getFirstPropertyValue('tzid');
            // A zone already known (from an earlier file, or one ical.js ships) is kept as it is.
            if (typeof tzid === 'string' && !ICAL.TimezoneService.has(tzid)) ICAL.TimezoneService.register(zone);
        }

        const components = calendar.getAllSubcomponents('vevent');
        // Changed or moved occurrences of a repeating event sit in their own VEVENT with a RECURRENCE-ID.
        const exceptions = new Map<string, ICAL.Component[]>();
        const masters: ICAL.Component[] = [];
        for (const component of components) {
            const uid = String(component.getFirstPropertyValue('uid') ?? '');
            if (uid && component.hasProperty('recurrence-id')) {
                const list = exceptions.get(uid);
                if (list) list.push(component);
                else exceptions.set(uid, [component]);
            } else {
                masters.push(component);
            }
        }
        const masterUids = new Set(masters.map(m => String(m.getFirstPropertyValue('uid') ?? '')));

        const add = (event: CalendarFileEvent | 'tooLong' | 'cancelled' | null) => {
            if (event === 'tooLong') result.tooLong++;
            else if (event === 'cancelled') result.cancelled++;
            else if (event && !seen.has(event.sourceId)) {
                seen.add(event.sourceId);
                result.events.push(event);
            }
        };

        for (const component of masters) {
            const event = new ICAL.Event(component);
            if (!event.startDate) continue;
            if (!event.isRecurring()) {
                add(toEvent(event.component, event.uid, null, event.startDate, eventEnd(event)));
                continue;
            }

            for (const exception of exceptions.get(event.uid) ?? []) event.relateException(exception);
            const iterator = event.iterator();
            const masterZone = tzidOf(component);
            for (let i = 0, next = iterator.next(); next && i < MAX_OCCURRENCES_PER_SERIES; i++, next = iterator.next()) {
                if (toUtc(next, masterZone).getTime() > horizon) break;
                const details = event.getOccurrenceDetails(next);
                add(toEvent(details.item.component, event.uid, details.recurrenceId, details.startDate, details.endDate, masterZone));
            }
        }

        // A changed occurrence whose repeating event isn't in the file still happened: keep it on its own.
        for (const [uid, list] of exceptions) {
            if (masterUids.has(uid)) continue;
            for (const component of list) {
                const event = new ICAL.Event(component);
                if (!event.startDate) continue;
                add(toEvent(component, uid, event.recurrenceId, event.startDate, eventEnd(event)));
            }
        }
    }

    result.events.sort((a, b) => a.startTime.localeCompare(b.startTime));
    return result;
}

function toEvent(
    component: ICAL.Component,
    uid: string,
    recurrenceId: ICAL.Time | null,
    start: ICAL.Time,
    end: ICAL.Time | null,
    fallbackZone: string | null = null,
): CalendarFileEvent | 'tooLong' | 'cancelled' | null {
    if (String(component.getFirstPropertyValue('status') ?? '').toUpperCase() === 'CANCELLED') return 'cancelled';

    const zone = tzidOf(component) ?? fallbackZone;
    const startDate = toUtc(start, zone);
    let endDate = end ? toUtc(end, zone) : null;
    if (!endDate || endDate <= startDate) {
        endDate = new Date(startDate.getTime() + (start.isDate ? 24 * 60 * 60 * 1000 : DEFAULT_EVENT_MS));
    }
    if (Number.isNaN(startDate.getTime()) || Number.isNaN(endDate.getTime())) return null;
    if (endDate.getTime() - startDate.getTime() > MAX_EVENT_MS) return 'tooLong';

    const summary = cleanText(String(component.getFirstPropertyValue('summary') ?? ''));
    const location = cleanText(String(component.getFirstPropertyValue('location') ?? ''));
    const notes = cleanText(String(component.getFirstPropertyValue('description') ?? ''), true);
    const description = [notes, location && `Location: ${location}`].filter(Boolean).join('\n\n');

    // The occurrence a changed or repeating event stands for. Dates without a time stay as written, so the id
    // doesn't depend on the time zone of whoever imports it.
    const occurrence = recurrenceId
        ? (recurrenceId.isDate ? recurrenceId.toString() : toUtc(recurrenceId, zone).toISOString())
        : null;
    const id = uid || `no-uid|${summary}|${startDate.toISOString()}`;

    return {
        sourceId: occurrence ? `${id}|${occurrence}` : id,
        title: clip(summary, MAX_TITLE_LENGTH),
        description: description ? clip(description, MAX_DESCRIPTION_LENGTH) : null,
        startTime: startDate.toISOString(),
        endTime: endDate.toISOString(),
    };
}

function eventEnd(event: ICAL.Event): ICAL.Time | null {
    // ical.js works out DTEND from DURATION when there is no DTEND.
    return event.component.hasProperty('dtend') || event.component.hasProperty('duration') ? event.endDate : null;
}

function tzidOf(component: ICAL.Component): string | null {
    const tzid = component.getFirstProperty('dtstart')?.getParameter('tzid');
    return typeof tzid === 'string' && tzid ? tzid : null;
}

/**
 * A calendar time as a moment. UTC times and times in a zone the file described are converted by ical.js.
 * A time in a zone the file named but didn't describe is converted with the browser's own zone data, and an
 * all-day date or a time with no zone at all is read in the importer's local time, as Google shows it.
 */
export function toUtc(time: ICAL.Time, tzid: string | null): Date {
    if (time.isDate) return new Date(time.year, time.month - 1, time.day);
    const zone = time.zone;
    if (zone && zone !== ICAL.Timezone.localTimezone) return time.toJSDate();
    // ical.js keeps the TZID it couldn't resolve on the time, though its types leave it out.
    const name = (time as ICAL.Time & { timezone?: string }).timezone || tzid;
    if (name) {
        const utc = zonedToUtc(time, name);
        if (utc) return utc;
    }
    return new Date(time.year, time.month - 1, time.day, time.hour, time.minute, time.second);
}

const offsetFormats = new Map<string, Intl.DateTimeFormat | null>();

function offsetFormat(timeZone: string) {
    if (!offsetFormats.has(timeZone)) {
        try {
            offsetFormats.set(timeZone, new Intl.DateTimeFormat('en-US', {
                timeZone, hourCycle: 'h23',
                year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric', second: 'numeric',
            }));
        } catch {
            // Not a zone name the browser knows, such as a Windows zone name.
            offsetFormats.set(timeZone, null);
        }
    }
    return offsetFormats.get(timeZone) ?? null;
}

// How far the zone's clock is ahead of UTC at the given moment, in ms.
function zoneOffset(format: Intl.DateTimeFormat, at: number) {
    const parts = Object.fromEntries(format.formatToParts(new Date(at)).map(p => [p.type, p.value]));
    const wall = Date.UTC(+parts.year, +parts.month - 1, +parts.day, +parts.hour, +parts.minute, +parts.second);
    return wall - Math.floor(at / 1000) * 1000;
}

function zonedToUtc(time: ICAL.Time, timeZone: string): Date | null {
    const format = offsetFormat(timeZone);
    if (!format) return null;
    const wall = Date.UTC(time.year, time.month - 1, time.day, time.hour, time.minute, time.second);
    // Twice, so a time near a daylight saving change lands on the offset in force at that moment.
    const first = wall - zoneOffset(format, wall);
    const second = wall - zoneOffset(format, first);
    return new Date(second);
}

const ENTITIES: Record<string, string> = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ' };

/** Removes markup, again and again until none is left, so pieces like "<scr<b>ipt>" can't join into a tag. */
function stripTags(html: string) {
    let previous;
    let text = html;
    do {
        previous = text;
        text = text.replace(/<[^<>]*>/g, '');
    } while (text !== previous);
    return text;
}

/** Google stores descriptions as simple HTML. Keeps the words and line breaks, drops the markup. */
function cleanText(value: string, multiline = false) {
    let text = value;
    if (multiline) {
        text = stripTags(text
            .replace(/<br\s*\/?>/gi, '\n')
            .replace(/<\/(p|div|li)>/gi, '\n'))
            .replace(/&(#\d+|#x[0-9a-f]+|[a-z]+);/gi, (match, code: string) => {
                if (code[0] === '#') {
                    const point = code[1].toLowerCase() === 'x' ? parseInt(code.slice(2), 16) : parseInt(code.slice(1), 10);
                    return point > 0 && point <= 0x10ffff ? String.fromCodePoint(point) : '';
                }
                return ENTITIES[code.toLowerCase()] ?? match;
            })
            .replace(/[ \t]+\n/g, '\n')
            .replace(/\n{3,}/g, '\n\n');
    } else {
        text = text.replace(/\s+/g, ' ');
    }
    return text.trim();
}

function clip(text: string, max: number) {
    const chars = Array.from(text);
    return chars.length <= max ? text : chars.slice(0, max - 1).join('').trimEnd() + '…';
}

function displayFileName(path: string) {
    return path.split('/').pop()?.replace(/\.ics$/i, '') || 'Calendar';
}

// A small zip reader: Google's export is a zip with one .ics per calendar, stored or deflated.
async function unzipCalendars(buffer: ArrayBuffer): Promise<NamedText[]> {
    const view = new DataView(buffer);
    const bytes = new Uint8Array(buffer);

    // The end of central directory record sits in the last 64 KB + 22 bytes.
    let end = -1;
    for (let i = bytes.length - 22; i >= Math.max(0, bytes.length - 65_557); i--) {
        if (view.getUint32(i, true) === 0x06054b50) {
            end = i;
            break;
        }
    }
    if (end < 0) throw new CalendarFileError("This zip file can't be read.");

    const count = view.getUint16(end + 10, true);
    let offset = view.getUint32(end + 16, true);
    const texts: NamedText[] = [];
    let unpacked = 0;
    const decoder = new TextDecoder();

    for (let i = 0; i < count; i++) {
        if (offset + 46 > bytes.length || view.getUint32(offset, true) !== 0x02014b50) throw new CalendarFileError("This zip file can't be read.");
        const method = view.getUint16(offset + 10, true);
        const packedSize = view.getUint32(offset + 20, true);
        const size = view.getUint32(offset + 24, true);
        const nameLength = view.getUint16(offset + 28, true);
        const extraLength = view.getUint16(offset + 30, true);
        const commentLength = view.getUint16(offset + 32, true);
        const localOffset = view.getUint32(offset + 42, true);
        const name = decoder.decode(bytes.subarray(offset + 46, offset + 46 + nameLength));
        offset += 46 + nameLength + extraLength + commentLength;

        if (!/\.ics$/i.test(name) || name.startsWith('__MACOSX/')) continue;
        unpacked += size;
        if (unpacked > MAX_UNPACKED_BYTES) throw new CalendarFileError('The calendars in this zip are too big to import.');
        if (localOffset + 30 > bytes.length || view.getUint32(localOffset, true) !== 0x04034b50) throw new CalendarFileError("This zip file can't be read.");

        const dataStart = localOffset + 30 + view.getUint16(localOffset + 26, true) + view.getUint16(localOffset + 28, true);
        const packed = bytes.subarray(dataStart, dataStart + packedSize);
        let data: Uint8Array;
        if (method === 0) {
            data = packed;
        } else if (method === 8) {
            data = await inflate(packed, size);
        } else {
            throw new CalendarFileError(`${displayFileName(name)} is packed in a way that can't be read. Unzip it and pick the .ics file.`);
        }
        texts.push({ name, text: decoder.decode(data) });
    }
    return texts;
}

async function inflate(packed: Uint8Array, expectedSize: number): Promise<Uint8Array> {
    const stream = new Blob([packed as BlobPart]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
    const reader = stream.getReader();
    const chunks: Uint8Array[] = [];
    let total = 0;
    for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        total += value.length;
        // The size in the zip's directory can lie; stop a file that unpacks to far more than it claimed.
        if (total > expectedSize + 1024 || total > MAX_UNPACKED_BYTES) {
            await reader.cancel();
            throw new CalendarFileError('The calendars in this zip are too big to import.');
        }
        chunks.push(value);
    }
    const out = new Uint8Array(total);
    let at = 0;
    for (const chunk of chunks) {
        out.set(chunk, at);
        at += chunk.length;
    }
    return out;
}
