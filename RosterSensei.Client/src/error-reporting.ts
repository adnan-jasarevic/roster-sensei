import * as Sentry from '@sentry/react';

// Crash reports to Sentry. Only on when the build has VITE_SENTRY_DSN, so local builds send nothing.
// Errors only: no performance tracing, session replay or visit counts, to stay inside the free plan.
//
// Reports carry no personal data: no user, IP, cookies, headers or query strings, and long IDs or tokens in
// paths (invite links, team IDs) are masked.
const dsn = import.meta.env.VITE_SENTRY_DSN as string | undefined;

export const errorReportingEnabled = Boolean(dsn);

// Long base64url or GUID-like path segments, e.g. /invites/3f2a...; short words like /teams stay readable.
const idLikeSegment = /^[A-Za-z0-9_-]{20,}$/;

export function scrubUrl(url: string | undefined): string | undefined {
    if (!url) return url;
    const cut = url.search(/[?#]/);
    const base = cut < 0 ? url : url.slice(0, cut);
    const schemeEnd = base.indexOf('://');
    const pathStart = schemeEnd < 0 ? 0 : base.indexOf('/', schemeEnd + 3);
    if (pathStart < 0) return base;
    const path = base
        .slice(pathStart)
        .split('/')
        .map((segment) => (idLikeSegment.test(segment) ? ':id' : segment))
        .join('/');
    return base.slice(0, pathStart) + path;
}

export function scrubEvent<T extends Sentry.ErrorEvent>(event: T): T {
    delete event.user;
    if (event.request) {
        event.request = { url: scrubUrl(event.request.url), method: event.request.method };
    }
    return event;
}

export function scrubBreadcrumb(breadcrumb: Sentry.Breadcrumb): Sentry.Breadcrumb | null {
    // Console output can hold anything the app logged; leave it out.
    if (breadcrumb.category === 'console') return null;
    const data = breadcrumb.data;
    if (!data) return breadcrumb;
    const scrubbed = { ...data };
    // fetch/xhr use url, page changes use from/to.
    for (const key of ['url', 'from', 'to']) {
        if (typeof scrubbed[key] === 'string') scrubbed[key] = scrubUrl(scrubbed[key]);
    }
    return { ...breadcrumb, data: scrubbed };
}

export function startErrorReporting() {
    if (!dsn) return;
    Sentry.init({
        dsn,
        environment: import.meta.env.MODE,
        release: import.meta.env.VITE_SENTRY_RELEASE as string | undefined,
        dataCollection: {
            userInfo: false,
            cookies: false,
            httpHeaders: false,
            httpBodies: [],
            urlQueryParams: false,
        },
        sampleRate: 1,
        // On by default: a ping for every visit, which isn't an error.
        integrations: (defaults) => defaults.filter((integration) => integration.name !== 'BrowserSession'),
        beforeSend: scrubEvent,
        beforeBreadcrumb: scrubBreadcrumb,
    });
}

// For createRoot: render errors, including ones an error boundary (e.g. the router's) shows a fallback for.
// Setting onCaughtError replaces React's own console log, so it logs them again.
export const reactErrorHandlers = errorReportingEnabled
    ? {
          onUncaughtError: Sentry.reactErrorHandler(),
          onCaughtError: Sentry.reactErrorHandler((error) => console.error(error)),
      }
    : {};
