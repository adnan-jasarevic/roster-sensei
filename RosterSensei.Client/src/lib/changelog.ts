import { format, parseISO } from 'date-fns';

// Newest release first. A release adds an entry at the top; the app's version is read from it.
// Version numbers: a fix bumps the last number (0.9.1), new features the middle one (0.10.0).
//
// Changes that are merged but not released yet collect in UNRELEASED. Nobody sees them in the app: not on
// the Changelog page, not in the "What's new" popup, and the version stays the same. Releasing moves them
// into a new entry at the top of CHANGELOG, with a version, date and summary, and empties UNRELEASED.

export interface ChangelogGroup {
    title: string;
    items: string[];
}

export interface ChangelogEntry {
    version: string;
    /** yyyy-MM-dd */
    date: string;
    /** One or two sentences, shown in the "What's new" popup and above the list. */
    summary: string;
    groups: ChangelogGroup[];
}

export const UNRELEASED: ChangelogGroup[] = [
    {
        title: 'New',
        items: [
            'Import a calendar once, for when you move over from Google Calendar or another calendar: from a Google export, an .ics file or a calendar link, past and future events included.',
            'Keep a calendar in sync, like your Pracc.com scrims or a Google Calendar: new, moved and cancelled events follow on their own, under the event type you pick.',
            'Linked calendars can also add each upcoming scrim to the Matches page, ready for results and demos.',
            'Statistics: round win rate after getting the first kill (5v4) and after losing a player first (4v5), for both sides, T and CT, and per map.',
            'Statistics: opening kills, first deaths and opening success for each player.',
            'Demo import shows the 5v4 and 4v5 rounds of the demo before saving. Demos imported earlier count once they are imported again.',
        ],
    },
];

export const CHANGELOG: ChangelogEntry[] = [
    {
        version: '0.9.0',
        date: '2026-12-17',
        summary: 'The first public beta. Everything below is what Roster Sensei can do today. Thanks for trying it, and send feedback if something breaks or is missing.',
        groups: [
            {
                title: 'Accounts',
                items: [
                    'Sign in with Steam. No email or password is ever stored.',
                    'Change your display name, download everything stored about you, or delete your account from the Account page.',
                    'Send feedback straight to the developer from the top bar or the Account page.',
                ],
            },
            {
                title: 'Teams',
                items: [
                    'Create up to 3 teams and switch between every team you are in.',
                    'Roles: Captain, Officers, Players and Coaches. Officers and Coaches have the same rights as the Captain.',
                    'The Owner manages roles, removes players, transfers ownership and deletes the team.',
                    'Invite players with a link that works once and expires after 72 hours.',
                    'The roster shows each member\'s Steam name and avatar.',
                ],
            },
            {
                title: 'Calendar and availability',
                items: [
                    'Plan praccs, official matches, VOD reviews and more in month, week, day and agenda views.',
                    'Pick your own event types, rename and recolour them, and mark off days.',
                    'Availability (When2Play): paint when you can play, with a usual week and changes for single dates.',
                    'A heatmap shows when the team is free, and the calendar marks times when 5 players are free together.',
                    'Reminders in the notification bell for players who haven\'t filled in the coming week.',
                ],
            },
            {
                title: 'Matches and stats',
                items: [
                    'Schedule and record matches with maps, score, format, tournament and notes, and edit any of them later.',
                    'Record lineups with roles, ratings and each player\'s kills, deaths, assists, ADR and HS%.',
                    'Import a CS2 demo into a match. It is read in your browser and never uploaded.',
                    'Match details with a full scoreboard, and player statistics with filters for period, map and match type.',
                    'Map Pool: every member rates each map\'s T and CT side.',
                    'A dashboard with win rate, recent results and upcoming matches.',
                ],
            },
        ],
    },
];

/** e.g. "17 December 2026" */
export const releaseDate = (entry: ChangelogEntry) => format(parseISO(entry.date), 'd MMMM yyyy');

export const LATEST_RELEASE = CHANGELOG[0];
export const APP_VERSION = LATEST_RELEASE.version;

/** Anything before 1.0.0 is a beta. */
export const IS_BETA = APP_VERSION.startsWith('0.');

/** "0.9.0 Beta", or just "1.2.0" once out of beta. */
export const VERSION_LABEL = IS_BETA ? `${APP_VERSION} Beta` : APP_VERSION;

const SEEN_VERSION_KEY = 'rs-seen-version';

/** Whether this browser has already seen the "What's new" popup for the current version. */
export function hasSeenLatest() {
    try {
        return localStorage.getItem(SEEN_VERSION_KEY) === APP_VERSION;
    } catch {
        // Storage blocked: don't show the popup on every page load.
        return true;
    }
}

export function markLatestSeen() {
    try {
        localStorage.setItem(SEEN_VERSION_KEY, APP_VERSION);
    } catch {
        // It just shows again next time.
    }
}
