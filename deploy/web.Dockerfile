# The website and the Caddy server in front of everything. Built from the repository root:
#   docker build -f deploy/web.Dockerfile --build-arg SITE_URL=https://rostersensei.duckdns.org .
FROM --platform=$BUILDPLATFORM node:22-alpine AS build
WORKDIR /src
COPY RosterSensei.Client/package.json RosterSensei.Client/package-lock.json ./
RUN npm ci
COPY RosterSensei.Client/ ./
# The API is served from the same address under /api, so the refresh cookie stays first-party.
ARG SITE_URL
ENV VITE_API_BASE_URL=/api \
    VITE_SITE_URL=$SITE_URL
RUN npx vite build
# The Content-Security-Policy needs the hash of the inline theme script in index.html.
COPY deploy/web/csp.mjs deploy/web/csp-policy.mjs /tools/
RUN node /tools/csp.mjs dist/index.html > /csp.caddy

FROM caddy:2-alpine
COPY deploy/web/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /csp.caddy /etc/caddy/csp.caddy
COPY --from=build /src/dist /srv
