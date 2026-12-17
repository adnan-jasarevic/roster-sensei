// Writes the Cloudflare Pages _headers file into the built site, with the same headers the Caddy setup
// sends (../web/Caddyfile). API responses come from the API with their own headers.
//   node deploy/cloudflare/headers.mjs RosterSensei.Client/dist
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { contentSecurityPolicy } from '../web/csp-policy.mjs';

const dist = process.argv[2];
const policy = contentSecurityPolicy(readFileSync(join(dist, 'index.html'), 'utf8'), { sentryDsn: process.env.VITE_SENTRY_DSN });

// Pages already answers with "Cache-Control: public, max-age=0, must-revalidate" unless told otherwise.
writeFileSync(join(dist, '_headers'), `/*
  Content-Security-Policy: ${policy}
  X-Content-Type-Options: nosniff
  X-Frame-Options: DENY
  Referrer-Policy: strict-origin-when-cross-origin
  Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=()
  Strict-Transport-Security: max-age=31536000

# Vite puts a content hash in every file name under /assets, so those never change.
/assets/*
  Cache-Control: public, max-age=31536000, immutable
`);
