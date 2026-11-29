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
