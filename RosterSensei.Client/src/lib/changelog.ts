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

export const UNRELEASED: ChangelogGroup[] = [];

export const CHANGELOG: ChangelogEntry[] = [
    {
        version: '0.12.1',
        date: '2026-12-25',
        summary: 'A page that breaks no longer leaves you with a blank screen, a broken linked calendar no longer slows the site down, and deleting your account also deletes your feedback.',
        groups: [
            {
                title: 'Bug fixes',
                items: [
                    'If a page breaks or can\'t load, you now see a message with a reload button instead of a blank screen, and the menu keeps working.',
                    'A linked calendar with a broken or extreme repeating event can no longer slow the site down for everyone. You get a message saying what to look for.',
                    'The menu on the left scrolls on short screens, so "Log out" is no longer cut off.',
                    'A map or series score can\'t be higher than 200, so a typo no longer ruins your statistics.',
                ],
            },
            {
                title: 'Stratbook',
                items: [
                    'The stratbook opens on a map that has strats if you haven\'t picked one before.',
                    'The tour now shows the stratbook and mentions the Opponents tab.',
                ],
            },
            {
                title: 'Privacy',
                items: [
                    'Deleting your account now also deletes the feedback you sent, and "Download my data" includes it.',
                    'The privacy page now covers feedback, the round results read from demos, and how long your name stays in notifications your teammates already got.',
                ],
            },
            {
                title: 'Open source',
                items: [
                    'Roster Sensei now has an open source license. The privacy page links to the source code and to the licenses of the software and fonts it uses.',
                ],
            },
        ],
    },
    {
        version: '0.12.0',
        date: '2026-12-24',
        summary: "Keep your team's strats in a stratbook you fill in like a spreadsheet, check your own job on the cheat sheet during a match, and see your record against every opponent.",
        groups: [
            {
                title: 'Stratbook',
                items: [
                    "Your team's strats now have a home: pick a map and a side to see each one with its round type, what every position does, a description, a video link and whether it's ready.",
                    'The Owner, Captain, Officers and Coaches write strats straight into the table, like in a spreadsheet, and it saves by itself. Everyone on the team can read them and add notes.',
                    'T and CT side each have their own five positions. Name them the way your team calls them and pick who plays each one.',
                    'Playing a match? The Cheat sheet tab knows your position and shows only your own job in every strat. Open a strat for everything else.',
                    'Add your own round types next to Setround, Forcebuy, Pistol, Antieco and Setup.',
                ],
            },
            {
                title: 'Opponents',
                items: [
                    'Every team you play now has its own page: your record against them, the last results, and how each map went. Find them under Matches, in the new Opponents tab.',
                    'Write scouting notes about an opponent, like their favourite maps, players and habits, for the whole team to read before the match.',
                    'Your existing matches are already sorted by opponent. If one team shows up under two names, like "NAVI" and "Natus Vincere", merge them and both names count as the same team from then on, also in linked calendars and demos.',
                    'The opponent field suggests teams you have played before.',
                ],
            },
            {
                title: 'Statistics',
                items: [
                    "Picking a map in player statistics now shows each player's win rate on that map. Before, a series you lost still counted as a loss on the map you won.",
                ],
            },
        ],
    },
    {
        version: '0.11.0',
        date: '2026-12-22',
        summary: "Try the app without an account, see your team's schedule in your phone's calendar, get more notifications, sign in with a password, and check your pistol round stats.",
        groups: [
            {
                title: 'Try it without an account',
                items: [
                    'Curious? Choose "Try it without signing in" on the sign-in page to look around a sample team with players, matches, a calendar, availability and statistics.',
                    'Change anything you like in the sample team. Nothing is saved: it all resets when you reload the page or leave.',
                    'A short tour walks you through the main parts of the app. Take it again any time from the bar at the top.',
                    'A few things need an account, like inviting players, importing demos and linking Steam. Sign up from the same bar to use them.',
                ],
            },
            {
                title: 'Calendar',
                items: [
                    "See your team's events and matches in Google Calendar, Apple Calendar or Outlook on your phone. Make your own private calendar link on the Account page and subscribe to it.",
                    "One link covers every team you're in. Leave a team and its events go away from your calendar.",
                    'Calendar apps check for changes on their own schedule, often every few hours, so a new or moved event can take a while to show up.',
                    'If your link gets into the wrong hands, make a new one on the Account page and the old one stops working. You can also turn it off.',
                ],
            },
            {
                title: 'Notifications',
                items: [
                    'The bell now tells you when an event or match is scheduled, moved or cancelled, when a result is added, and when you are put in a lineup.',
                    'Click one to go straight to the match or to that day on the calendar.',
                    'You are never told about your own changes, and changes that come in from a linked calendar stay quiet.',
                    'Choose which notifications you get on the Account page. Everything is on to start with, and availability reminders can be turned off too.',
                ],
            },
            {
                title: 'Statistics',
                items: [
                    'See how often your team wins the pistol rounds, for each half and on T and CT, from imported demos.',
                    'See how often your team wins the round right after winning a pistol round, and right after losing one.',
                    'See your round win rate in each half, in overtime and on T and CT, for all maps or one map at a time.',
                ],
            },
            {
                title: 'Account',
                items: [
                    "You can now sign up with a name and password instead of Steam. Adding an email is optional, and it's only used to sign in.",
                    'Sign in with your name or email and password, or with Steam as before.',
                    'Players who signed up with a password can link Steam later on the Account page, so their team sees their Steam name and avatar and demo imports match them automatically.',
                    'Change your password on the Account page. Doing so signs you out on your other devices.',
                    "A forgotten password can't be reset yet, so link Steam as a backup way to sign in.",
                    'After five wrong passwords in a row, the account is locked for 15 minutes to keep out people guessing.',
                ],
            },
            {
                title: 'Teams',
                items: [
                    'New teams get a "First steps" list on the dashboard: invite your players, link Steam, and add your first match or event.',
                    'Each step ticks itself off once it is done, and the list goes away when everything is done. You can also hide it yourself.',
                ],
            },
            {
                title: 'Privacy',
                items: [
                    'The privacy page now explains what is stored when you sign up with a password, and what your calendar link shows.',
                ],
            },
        ],
    },
    {
        version: '0.10.3',
        date: '2026-12-21',
        summary: 'The site wakes up faster after a quiet spell, and you can sign out on every device at once.',
        groups: [
            {
                title: 'Speed',
                items: [
                    'The site comes back much faster after it has been idle for a while.',
                    'After an update, the first page you open loads as quickly as the rest instead of hanging on a loading screen.',
                    'While the server starts, a progress bar shows how it is going, instead of an empty page.',
                    'A tab left open during an update reloads by itself instead of going blank when you open another page.',
                ],
            },
            {
                title: 'Calendar',
                items: [
                    'Linked calendars can now be up to 1 MB instead of 5 MB, which keeps the site stable when several teams sync at once. A bigger calendar can still be copied in once by importing it as a file.',
                ],
            },
            {
                title: 'Account',
                items: [
                    'New "Sign out everywhere" button on the Account page, for a lost phone or a computer you signed in on by mistake.',
                    'Names can no longer pile up so many accent marks on one letter that they draw over the rest of the page.',
                ],
            },
        ],
    },
    {
        version: '0.10.2',
        date: '2026-12-18',
        summary: 'Old lineups, demo stats and linked calendars now keep up when things change.',
        groups: [
            {
                title: 'Matches and demos',
                items: [
                    'Players who left the team stay in the lineups of matches they played, with their stats. You can still take them out yourself.',
                    'Changing the order of the maps in a match no longer loses their demo stats.',
                ],
            },
            {
                title: 'Calendar',
                items: [
                    'When an event in a linked calendar is renamed, for example from "vs TBD" to the real opponent, its match gets the new name too. An opponent you changed yourself stays as it is.',
                ],
            },
        ],
    },
    {
        version: '0.10.1',
        date: '2026-12-18',
        summary: 'Bug fixes for matches, demos, the calendar, availability and statistics.',
        groups: [
            {
                title: 'Matches and demos',
                items: [
                    'If two people edit the same match or its lineup at the same time, the second save no longer wipes out the first.',
                    'A series with the same map played twice keeps both scores when you edit it.',
                    'Adding a result without any score no longer saves it as a 0 - 0 draw.',
                    'You can now take a map off a match even if it has left the map pool.',
                    'Importing a better demo for a match that already has all its maps now replaces the old one.',
                    'Coaches you already saved stay on the match when you fix or replace a demo.',
                    'Adding a demo finds the match waiting for its result more reliably.',
                ],
            },
            {
                title: 'Calendar and availability',
                items: [
                    'The agenda view shows everything from today, including events that are already over.',
                    'The team view shows your latest availability, even if you switch to it right after a change.',
                    'You can no longer try to send a reminder when you\'re the only one who hasn\'t filled in the week.',
                ],
            },
            {
                title: 'Statistics and account',
                items: [
                    'Maps that were never played no longer count in the player statistics, and empty values stay at the bottom when you sort the scrim table.',
                    'Logging out now always keeps you logged out.',
                ],
            },
        ],
    },
    {
        version: '0.10.0',
        date: '2026-12-18',
        summary: 'Add a match straight from its demo, keep your calendar in sync with Pracc.com or Google Calendar, and see how your team does in 5v4 and 4v5 rounds.',
        groups: [
            {
                title: 'Matches and demos',
                items: [
                    'Add match and Add result now start with the demo: it fills in the score, map, players and stats, and you only check that it looks right.',
                    'A Bo2, Bo3 or Bo5 takes all its demos in one go.',
                    'Is a match still waiting for its result? Pick it while adding the demo, so it isn\'t added twice.',
                    'No demo at hand? Enter the result yourself and import the demo later from the match\'s details.',
                ],
            },
            {
                title: 'Calendar',
                items: [
                    'Keep a calendar in sync, like your Pracc.com scrims or a Google Calendar: new, moved and cancelled events follow on their own, under the event type you pick.',
                    'Linked calendars can also add each upcoming scrim to the Matches page, ready for results and demos.',
                    'Import a calendar once, for when you move over from Google Calendar or another calendar: from a Google export, an .ics file or a calendar link, past and future events included.',
                ],
            },
            {
                title: 'Statistics',
                items: [
                    'Round win rate after getting the first kill (5v4) and after losing a player first (4v5), for both sides, T and CT, and per map.',
                    'Opening kills, first deaths and opening success for each player.',
                    'These come from demos. Demos imported before this update count once they are imported again.',
                ],
            },
        ],
    },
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
