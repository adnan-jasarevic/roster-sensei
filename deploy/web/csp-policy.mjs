// The site's Content-Security-Policy, shared by the Caddy image (csp.mjs) and the Cloudflare Pages build
// (../cloudflare/headers.mjs). Inline scripts in the built index.html are allowed by their SHA-256 hash, so
// the policy never needs 'unsafe-inline' for scripts.
import { createHash } from 'node:crypto';

// Crash reports go straight to Sentry's ingest host, taken from the DSN the site was built with.
function sentryOrigin(dsn) {
    if (!dsn) return '';
    return new URL(dsn).origin;
}

export function contentSecurityPolicy(html, { sentryDsn } = {}) {
    const hashes = [...html.matchAll(/<script(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/g)]
        .map(([, body]) => `'sha256-${createHash('sha256').update(body).digest('base64')}'`);

    return [
        "default-src 'self'",
        // The demo reader compiles WebAssembly in a worker.
        `script-src 'self' 'wasm-unsafe-eval' ${hashes.join(' ')}`.trim(),
        "worker-src 'self'",
        "style-src 'self' 'unsafe-inline'",
        // Steam avatars, the same hosts the API accepts in SteamCommunityProfileProvider.SafeAvatarUrl.
        "img-src 'self' data: https://*.steamstatic.com https://steamstatic.com https://steamcdn-a.akamaihd.net",
        "font-src 'self'",
        `connect-src 'self' ${sentryOrigin(sentryDsn)}`.trim(),
        "manifest-src 'self'",
        "object-src 'none'",
        "base-uri 'self'",
        "form-action 'self'",
        "frame-ancestors 'none'",
    ].join('; ');
}
