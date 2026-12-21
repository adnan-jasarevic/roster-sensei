import type { AxiosAdapter } from 'axios';
import { isGuest, setGuest } from './session';

// Guest mode: someone tries the app without signing in. Every API request is answered in the browser by
// guest/guest-backend.ts, from a sample team, so nothing is sent to or saved on the server. Changes only
// live in memory: a reload, signing up or leaving guest mode throws them away.
//
//   signed out --enterGuestMode--> guest --exitGuestMode (Exit, Sign up, Log out) or a reload--> signed out
//
// The sample data and the fake backend are loaded on demand, so signed-in users never download them.

const loadBackend = () => import('./guest/guest-backend');

/** The adapter api.ts uses while in guest mode: answers the request from the in-memory sample team. */
export const guestAdapter: AxiosAdapter = config => loadBackend().then(backend => backend.handleGuestRequest(config));

// Set when guest mode starts, so the tour opens once on the first page.
let tourPending = false;

/** Fills a fresh sample team and turns guest mode on. */
export async function enterGuestMode() {
    const backend = await loadBackend();
    backend.resetGuestData();
    tourPending = true;
    setGuest(true);
}

/** Turns guest mode off and forgets every change made in it. */
export function exitGuestMode() {
    tourPending = false;
    if (!isGuest()) return;
    setGuest(false);
    void loadBackend().then(backend => backend.clearGuestData());
}

/** True from entering guest mode until the first tour closes: the moment to offer the tour. */
export const isGuestTourPending = () => tourPending;

export function markGuestTourSeen() {
    tourPending = false;
}
