import axios, { type AxiosError, type InternalAxiosRequestConfig } from 'axios';
import { getToken, rememberReturnPath, signIn, signOut } from './session';
import { type LoginResponse } from '../types';

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? 'https://localhost:7185/api';

const api = axios.create({
    baseURL: API_BASE_URL,
    headers: {
        'Content-Type': 'application/json',
    },
});

// Steam sign-in, refresh and logout carry the HttpOnly cookies, so they're sent with credentials.
// No other request needs them: the cookie is only for /api/Auth.
const isAuthRequest = (config: InternalAxiosRequestConfig) => /\/Auth\//.test(config.url ?? '');

api.interceptors.request.use((config) => {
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
    signOut();
    void api.post('/Auth/logout').catch(() => undefined);
}

type RetriableConfig = InternalAxiosRequestConfig & { _retried?: boolean };

// A 401 means the access token has expired (or is no good): refresh it once and send the request again.
// If the server refuses the refresh, the session is over. If the refresh can't reach the server, the
// request fails as it is and the user stays signed in, so a dropped connection doesn't log anyone out.
// Login, refresh and logout themselves are left alone, so wrong credentials still show their own error.
api.interceptors.response.use(
    (response) => response,
    async (error: AxiosError) => {
        const config = error.config as RetriableConfig | undefined;
        if (error.response?.status !== 401 || !config || isAuthRequest(config)) {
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
