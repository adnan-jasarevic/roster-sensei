import { format, isValid, parse } from 'date-fns';
import type { AppNotification } from '../types';

/** A "yyyy-MM-dd" date as local midnight, or null when it isn't one. */
export const parseIsoDate = (date: string | null | undefined) => {
    if (!date || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return null;
    const parsed = parse(date, 'yyyy-MM-dd', new Date());
    return isValid(parsed) ? parsed : null;
};

/** Where clicking a notification goes. */
export const availabilityWeekLink = (weekStart: string) => `/availability?week=${weekStart}`;

export interface NotificationView {
    message: string;
    /** Where clicking it goes. */
    to: string;
}

/** How the bell shows a notification, or null for a type this client doesn't know. */
export function describeNotification(notification: AppNotification): NotificationView | null {
    const weekStart = notification.data.weekStart;
    const week = parseIsoDate(weekStart);
    if (!week) return null;
    const weekText = format(week, 'd MMMM');
    const sentBy = notification.data.sentBy;

    switch (notification.type) {
        case 'AvailabilityReminder':
            return { message: `Fill in when you can play in the week of ${weekText}.`, to: availabilityWeekLink(weekStart) };
        case 'AvailabilityNudge':
            return {
                message: sentBy
                    ? `${sentBy} asked you to fill in when you can play in the week of ${weekText}.`
                    : `Your team asked you to fill in when you can play in the week of ${weekText}.`,
                to: availabilityWeekLink(weekStart),
            };
        default:
            return null;
    }
}
