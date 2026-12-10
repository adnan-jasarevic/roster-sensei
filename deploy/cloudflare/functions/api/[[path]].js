// Cloudflare Pages Function: passes /api/* on to the API on Render, so the site and the API share one
// address and the refresh cookie stays first-party (SameSite=Strict).
// Pages secrets: API_ORIGIN, e.g. https://roster-sensei-api.onrender.com, and PROXY_SECRET, the same value as
// the API's TrustedProxy:Secret. The API refuses requests without it, so nobody can go around this proxy.
const DROPPED = ['host', 'x-proxy-secret', 'x-client-ip', 'x-forwarded-for', 'x-real-ip', 'forwarded'];

export async function onRequest({ request, env }) {
    const url = new URL(request.url);
    const target = new URL(url.pathname + url.search, env.API_ORIGIN);

    const headers = new Headers(request.headers);
    for (const name of DROPPED)
        headers.delete(name);
    headers.set('X-Proxy-Secret', env.PROXY_SECRET);
    // Set by Cloudflare itself; a visitor can't choose it.
    headers.set('X-Client-IP', request.headers.get('CF-Connecting-IP') ?? '');

    return fetch(target, {
        method: request.method,
        headers,
        body: ['GET', 'HEAD'].includes(request.method) ? undefined : request.body,
        // Redirects from the API go back to the browser as they are.
        redirect: 'manual',
    });
}
