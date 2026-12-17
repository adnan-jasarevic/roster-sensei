import { CalendarFileError, calendarTexts, readCalendars, type NamedText } from './calendar-file';

// Reads the calendar files picked in the import dialog, off the main thread. Ended by the page when done.
self.onmessage = async (message: MessageEvent<{ files: File[] }>) => {
    try {
        const texts: NamedText[] = [];
        for (const file of message.data.files) texts.push(...await calendarTexts(file, file.name));
        self.postMessage({ type: 'done', calendars: readCalendars(texts) });
    } catch (failure) {
        self.postMessage({
            type: 'failed',
            message: failure instanceof CalendarFileError ? failure.message : "This file couldn't be read as a calendar.",
        });
    }
};
