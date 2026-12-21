import { format, isValid, parse, parseISO } from 'date-fns';
import type { AppNotification } from '../types';

/** A "yyyy-MM-dd" date as local midnight, or null when it isn't one. */
export const parseIsoDate = (date: string | null | undefined) => {
    if (!date || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return null;
    const parsed = parse(date, 'yyyy-MM-dd', new Date());
    return isValid(parsed) ? parsed : null;
};

/** A full ISO time (the API sends UTC), or null when it isn't one. */
const parseTime = (value: string | null | undefined) => {
    if (!value || !/^\d{4}-\d{2}-\d{2}T/.test(value)) return null;
    const parsed = parseISO(value);
    return isValid(parsed) ? parsed : null;
};

/** Where clicking a notification goes. */
export const availabilityWeekLink = (weekStart: string) => `/availability?week=${weekStart}`;
/** The calendar, opened on the day of this time in the reader's time zone. */
export const calendarDayLink = (time: Date) => `/calendar?date=${format(time, 'yyyy-MM-dd')}`;
/** The Matches page with this match's details open. */
export const matchLink = (matchId: string) => `/matches?match=${matchId}`;

/** What a notification is about, for its icon. */
export type NotificationKind = 'availability' | 'scheduled' | 'moved' | 'cancelled' | 'result' | 'lineup';

export interface NotificationView {
    message: string;
    /** Where clicking it goes. */
    to: string;
    kind: NotificationKind;
}

const whenText = (time: Date) => format(time, 'EEE d MMM, HH:mm');

/** How the bell shows a notification, or null for a type this client doesn't know or data it can't read. */
export function describeNotification(notification: AppNotification): NotificationView | null {
    switch (notification.type) {
        case 'AvailabilityReminder':
        case 'AvailabilityNudge':
            return describeReminder(notification);
        case 'EventScheduled':
        case 'EventMoved':
        case 'EventCancelled':
            return describeEvent(notification);
        case 'MatchScheduled':
        case 'MatchMoved':
        case 'MatchCancelled':
        case 'MatchResult':
        case 'LineupAdded':
            return describeMatch(notification);
        default:
            return null;
    }
}

function describeReminder(notification: AppNotification): NotificationView | null {
    const weekStart = notification.data.weekStart;
    const week = parseIsoDate(weekStart);
    if (!week) return null;
    const weekText = format(week, 'd MMMM');
    const sentBy = notification.data.sentBy;
    const to = availabilityWeekLink(weekStart);

    if (notification.type === 'AvailabilityReminder') {
        return { message: `Fill in when you can play in the week of ${weekText}.`, to, kind: 'availability' };
    }
    return {
        message: sentBy
            ? `${sentBy} asked you to fill in when you can play in the week of ${weekText}.`
            : `Your team asked you to fill in when you can play in the week of ${weekText}.`,
        to,
        kind: 'availability',
    };
}

function describeEvent(notification: AppNotification): NotificationView | null {
    const { title, by } = notification.data;
    const start = parseTime(notification.data.start);
    if (!start || !title) return null;
    const who = by || 'Your team';
    const to = calendarDayLink(start);

    switch (notification.type) {
        case 'EventScheduled':
            return { message: `${who} planned ${title} for ${whenText(start)}.`, to, kind: 'scheduled' };
        case 'EventMoved':
            return { message: `${who} moved ${title} to ${whenText(start)}.`, to, kind: 'moved' };
        default:
            return { message: `${who} cancelled ${title} on ${whenText(start)}.`, to, kind: 'cancelled' };
    }
}

function describeMatch(notification: AppNotification): NotificationView | null {
    const { matchId, opponent, matchType, by, score, outcome } = notification.data;
    const date = parseTime(notification.data.date);
    if (!matchId || !/^\d+$/.test(matchId) || !opponent || !date) return null;
    const who = by || 'Your team';
    const match = `${matchType === 'Official' ? 'the official match' : 'the scrim'} against ${opponent}`;
    const aMatch = `${matchType === 'Official' ? 'an official match' : 'a scrim'} against ${opponent}`;
    const to = matchLink(matchId);

    switch (notification.type) {
        case 'MatchScheduled':
            return { message: `${who} scheduled ${aMatch} for ${whenText(date)}.`, to, kind: 'scheduled' };
        case 'MatchMoved':
            return { message: `${who} moved ${match} to ${whenText(date)}.`, to, kind: 'moved' };
        case 'MatchCancelled':
            return { message: `${who} cancelled ${match} on ${whenText(date)}.`, to, kind: 'cancelled' };
        case 'LineupAdded':
            return { message: `${who} put you in the lineup for ${match} on ${whenText(date)}.`, to, kind: 'lineup' };
        default: {
            const verdict = outcome === 'Win' ? 'You won' : outcome === 'Loss' ? 'You lost' : outcome === 'Draw' ? 'You drew' : null;
            const message = verdict && score
                ? `${verdict} ${match}, ${score}.`
                : `The result of ${match} is in.`;
            return { message, to, kind: 'result' };
        }
    }
}
