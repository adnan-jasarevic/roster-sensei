import type { TourStep } from '../components/tour';

// The walkthroughs shown by components/tour.tsx. A step points at an element marked with a `data-tour`
// attribute, so a tour doesn't break when a page's layout or styling changes. Any page can be the start:
// the tour opens each step's page itself.
//
// GUEST_TOUR is for people trying the app in guest mode. The same steps (minus the last one, about signing
// up) suit a signed-in user who has just created a team: see MAIN_FEATURES.

/** The main features, one stop each. Shared by every tour that introduces the app. */
export const MAIN_FEATURES: readonly TourStep[] = [
    {
        path: '/team',
        target: '[data-tour="roster"]',
        title: 'Your roster',
        body: 'Everyone on the team, with their role. The Owner changes roles, and the Owner, Captain, Officers and Coaches invite players with a link.',
    },
    {
        path: '/matches',
        target: '[data-tour="matches"]',
        title: 'Matches',
        body: 'Every scrim and official match, with the score per map, who played and how they rated. Open one to see the details, or add a result. The Opponents tab shows your record against each team.',
    },
    {
        path: '/calendar',
        target: '[data-tour="calendar"]',
        title: 'Calendar',
        body: 'Plan praccs, VOD reviews and matches. Drag an event to move it, and mark days off when nobody plays.',
    },
    {
        path: '/availability',
        target: '[data-tour="availability"]',
        title: 'Availability',
        body: 'Everyone paints when they can play. Whenever five players are free at the same time, it shows here and on the calendar.',
    },
    {
        path: '/statistics',
        target: '[data-tour="statistics"]',
        title: 'Statistics',
        body: 'Which maps your team really wins, how your form is going, and how each player performs.',
    },
    {
        path: '/map-pool',
        target: '[data-tour="map-pool"]',
        title: 'Map pool',
        body: 'Each player rates how strong they feel on every map, for T and CT. Handy when picking and banning.',
    },
    {
        path: '/stratbook',
        target: '[data-tour="stratbook"]',
        title: 'Stratbook',
        body: "Your team's strats for every map and side, written straight into the table. During a match, the Cheat sheet tab shows only your own job.",
    },
];

export const GUEST_TOUR: readonly TourStep[] = [
    {
        path: '/dashboard',
        title: 'Welcome to Roster Sensei',
        body: "This is a sample team, so you can try everything. Change whatever you like: it stays in this tab only, and nothing is saved. Here's a quick look around.",
    },
    ...MAIN_FEATURES,
    {
        target: '[data-tour="guest-sign-up"]',
        title: 'Make it yours',
        body: 'When you are ready, sign up to create your own team and invite your players. You can take this tour again from the guest bar.',
    },
];
