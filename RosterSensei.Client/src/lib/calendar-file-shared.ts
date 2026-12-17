// What the calendar file reader hands back, kept apart from the reader so the page doesn't load ical.js.

/** Biggest file accepted. A busy calendar with years of history is a few MB. */
export const MAX_CALENDAR_FILE_BYTES = 25 * 1024 * 1024;

export interface CalendarFileEvent {
    /** UID, plus the occurrence for a repeating event. The API skips ids it already has. */
    sourceId: string;
    title: string;
    description: string | null;
    /** ISO, UTC. */
    startTime: string;
    endTime: string;
}

export interface CalendarFileCalendar {
    /** The calendar's name from the file, or the file name. */
    name: string;
    events: CalendarFileEvent[];
    /** Events left out because they last longer than 14 days. */
    tooLong: number;
    /** Cancelled events and occurrences, which aren't copied. */
    cancelled: number;
}
