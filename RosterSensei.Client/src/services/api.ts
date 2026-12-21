import axios, { type AxiosError, type InternalAxiosRequestConfig } from 'axios';
import { getToken, isGuest, rememberReturnPath, signIn, signOut } from './session';
import { type LoginResponse } from '../types';
import { API_BASE_URL } from './api-base-url';
import { ensureAwake, isGatewayStatus, markServerAnswered, mightBeAsleep } from './server-wake';
import { exitGuestMode, guestAdapter } from './guest-mode';

const api = axios.create({
    baseURL: API_BASE_URL,
    headers: {
        'Content-Type': 'application/json',
    },
});

// Signing in, refresh and logout carry the HttpOnly cookies, so they're sent with credentials.
// No other request needs them: the cookie is only for /api/Auth.
const isAuthRequest = (config: InternalAxiosRequestConfig) => /\/Auth\//.test(config.url ?? '');

// The requests that sign in or hold the session themselves. Their 401 is an answer (wrong password, session
// over), not an expired access token. Other /Auth requests, like linking Steam, refresh and retry as usual.
const isSessionRequest = (config: InternalAxiosRequestConfig) =>
    /\/Auth\/(login|register|refresh|logout|steam|steam\/complete)$/.test(config.url ?? '');

// After a long quiet spell the API has probably gone to sleep: wait for it to wake (the app shows the
// waking screen meanwhile) instead of letting the request hang on its own.
api.interceptors.request.use(async (config) => {
    if (!isGuest() && mightBeAsleep()) await ensureAwake();
    return config;
});

api.interceptors.request.use((config) => {
    // Guest mode: the request is answered in the browser from sample data and never leaves it.
    if (isGuest()) {
        config.adapter = guestAdapter;
        return config;
    }
    const token = getToken();
    if (token && config.headers) {
        config.headers.Authorization = `Bearer ${token}`;
    }
    if (isAuthRequest(config)) {
        config.withCredentials = true;
    }
    return config;
});

// One refresh at a time: every request that gets a 401 while it runs waits for the same one.
let refreshing: Promise<string> | null = null;

// Swaps the refresh cookie for a new access token. Tabs take turns through a Web Lock, and one that waited
// finds the token the other tab already stored instead of spending the cookie again.
function refreshAfter(failedToken: string | null): Promise<string> {
    const current = getToken();
    if (current && current !== failedToken) return Promise.resolve(current);

    refreshing ??= withSessionLock(async () => {
        const latest = getToken();
        if (latest && latest !== failedToken) return latest;
        const response = await axios.post<LoginResponse>(`${API_BASE_URL}/Auth/refresh`, null, { withCredentials: true });
        // Logged out while this was on its way (here or in another tab): stay logged out.
        if (getToken() === null) throw new Error('Logged out during the refresh.');
        signIn(response.data.token);
        return response.data.token;
    }).finally(() => {
        refreshing = null;
    });
    return refreshing;
}

async function withSessionLock<T>(run: () => Promise<T>): Promise<T> {
    if (typeof navigator === 'undefined' || !navigator.locks) return run();
    return await navigator.locks.request('roster-sensei-session', run) as T;
}

/** Signs out here and sends the user to the login page, coming back to this page after signing in. */
function endSession() {
    signOut();
    if (window.location.pathname !== '/login') {
        rememberReturnPath(window.location.pathname + window.location.search);
        window.location.assign('/login');
    }
}

/** Logging out: forget the token here, and revoke the refresh cookie on the server without waiting for it. */
export function logOut() {
    if (isGuest()) {
        exitGuestMode();
        return;
    }
    signOut();
    void api.post('/Auth/logout').catch(() => undefined);
}

type RetriableConfig = InternalAxiosRequestConfig & { _retried?: boolean; _wakeRetried?: boolean };

// No answer at all, or a gateway error, usually means the API fell asleep while the page was open.
// Wait for it to wake, then send a GET again once. Anything else fails as it is: it may not be safe
// to send twice, and the user can try again once the server is back.
api.interceptors.response.use(
    (response) => {
        markServerAnswered();
        return response;
    },
    async (error: AxiosError) => {
        if (axios.isCancel(error)) return Promise.reject(error);
        const status = error.response?.status;
        if (status !== undefined && !isGatewayStatus(status)) {
            markServerAnswered();
            return Promise.reject(error);
        }

        const config = error.config as RetriableConfig | undefined;
        if (!config || config._wakeRetried || (config.method ?? 'get').toLowerCase() !== 'get') {
            void ensureAwake();
            return Promise.reject(error);
        }
        if (!(await ensureAwake()) || config.signal?.aborted) return Promise.reject(error);
        config._wakeRetried = true;
        return api(config);
    }
);

// A 401 means the access token has expired (or is no good): refresh it once and send the request again.
// If the server refuses the refresh, the session is over. If the refresh can't reach the server, the
// request fails as it is and the user stays signed in, so a dropped connection doesn't log anyone out.
// Signing in, refresh and logout themselves are left alone, so wrong credentials still show their own error.
api.interceptors.response.use(
    (response) => response,
    async (error: AxiosError) => {
        const config = error.config as RetriableConfig | undefined;
        if (error.response?.status !== 401 || !config || isSessionRequest(config)) {
            return Promise.reject(error);
        }

        const failedToken = String(config.headers?.Authorization ?? '').replace(/^Bearer /, '') || null;
        if (config._retried || !failedToken) {
            endSession();
            return Promise.reject(error);
        }

        let token: string;
        try {
            token = await refreshAfter(failedToken);
        } catch (refreshError) {
            const status = axios.isAxiosError(refreshError) ? refreshError.response?.status : undefined;
            if (status === 401 || status === 403) endSession();
            return Promise.reject(error);
        }

        config._retried = true;
        config.headers.Authorization = `Bearer ${token}`;
        return api(config);
    }
);

export default api;
