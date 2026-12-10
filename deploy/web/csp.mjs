// Prints the Caddy header line with the site's Content-Security-Policy for the built index.html.
import { readFileSync } from 'node:fs';
import { contentSecurityPolicy } from './csp-policy.mjs';

console.log(`header Content-Security-Policy "${contentSecurityPolicy(readFileSync(process.argv[2], 'utf8'))}"`);
