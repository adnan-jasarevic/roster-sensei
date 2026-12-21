// The signed-in session: the one place that knows where the access token is kept.
//
// The access token (a JWT, valid for 15 minutes) is kept in localStorage. The refresh token is an HttpOnly
// cookie that page scripts can't read; only the API's /Auth endpoints receive it. When the access token has
// expired, api.ts swaps the cookie for a new one and stores it here.
//
//   signed out --signIn--> signed in --a 401 from the API--> refreshing --new token--> signed in
//                                                                       --refused--> signed out
//              signed in --signOut (logout), or a 401 after a refresh--> signed out

const TOKEN_KEY = 'jwt_token';

/** The stored token, or null when signed out. */
export function getToken(): string | null {
    try {
        return localStorage.getItem(TOKEN_KEY);
    } catch {
        // Storage is blocked: nothing can be kept, so the user is signed out.
        return null;
    }
}

export const isSignedIn = () => getToken() !== null;

// Guest mode: trying the app without an account. The flag lives only in memory, so a reload ends it, and
// nothing about it is stored. While it's on, api.ts answers every request from sample data in the browser.
let guest = false;
const guestListeners = new Set<() => void>();

export const isGuest = () => guest;

/** Signed in, or trying the app as a guest: either way the app's pages can open. */
export const hasSession = () => guest || isSignedIn();

export function setGuest(on: boolean) {
    if (guest === on) return;
    guest = on;
    for (const listener of guestListeners) listener();
}

/** Calls back when guest mode starts or ends; returns the unsubscribe. */
export function subscribeGuest(listener: () => void): () => void {
    guestListeners.add(listener);
    return () => guestListeners.delete(listener);
}

export function signIn(token: string) {
    localStorage.setItem(TOKEN_KEY, token);
}

export function signOut() {
    try {
        localStorage.removeItem(TOKEN_KEY);
    } catch {
        // Nothing was stored in the first place.
    }
}

const RETURN_PATH_KEY = 'rs_after_sign_in';

/**
 * Remembers where a signed-out user was going (an invite link, say), so signing in can bring them back.
 * Kept per tab in sessionStorage, which survives the trip to Steam and back.
 */
export function rememberReturnPath(path: string) {
    if (!isSafeReturnPath(path)) return;
    try {
        sessionStorage.setItem(RETURN_PATH_KEY, path);
    } catch {
        // Storage is blocked: the user just lands on the dashboard.
    }
}

/** The remembered path, once: reading it forgets it. Null when there is none. */
export function takeReturnPath(): string | null {
    try {
        const path = sessionStorage.getItem(RETURN_PATH_KEY);
        sessionStorage.removeItem(RETURN_PATH_KEY);
        return path && isSafeReturnPath(path) ? path : null;
    } catch {
        return null;
    }
}

// Only paths on this site, so nothing stored can send the user somewhere else after signing in.
const isSafeReturnPath = (path: string) =>
    path.startsWith('/') && !path.startsWith('//') && !path.startsWith('/\\') && !path.startsWith('/login');
