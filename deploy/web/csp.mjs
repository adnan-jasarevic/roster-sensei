// Prints the Caddy header line with the site's Content-Security-Policy. Inline scripts in the built
// index.html are allowed by their SHA-256 hash, so the policy never needs 'unsafe-inline' for scripts.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

const html = readFileSync(process.argv[2], 'utf8');
const hashes = [...html.matchAll(/<script(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/g)]
    .map(([, body]) => `'sha256-${createHash('sha256').update(body).digest('base64')}'`);

const policy = [
    "default-src 'self'",
    // The demo reader compiles WebAssembly in a worker.
    `script-src 'self' 'wasm-unsafe-eval' ${hashes.join(' ')}`.trim(),
    "worker-src 'self'",
    "style-src 'self' 'unsafe-inline'",
    // Steam avatars, the same hosts the API accepts in SteamCommunityProfileProvider.SafeAvatarUrl.
    "img-src 'self' data: https://*.steamstatic.com https://steamstatic.com https://steamcdn-a.akamaihd.net",
    "font-src 'self'",
    "connect-src 'self'",
    "manifest-src 'self'",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
].join('; ');

console.log(`header Content-Security-Policy "${policy}"`);
