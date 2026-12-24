# Roster Sensei

A web app for amateur Counter-Strike 2 teams to manage their roster, schedule matches and track results.

**Live site: [roster-sensei.pages.dev](https://roster-sensei.pages.dev)**. Sign in with Steam (or sign up with a password), create a team and send your teammates an invite link.

It's free to use and runs on free hosting, so the first visit after a quiet spell can take up to a minute while the server wakes up. The site shows a loading screen meanwhile.

## Features

- **Accounts:** sign in with Steam, or with a name (or email) and password. The first Steam sign-in makes the account, with the Steam name as the starting display name (changeable on the Account page). Signing up with a password asks for a display name, an optional email and a password of at least 10 characters; the password is stored only as a hash, and the email is only used to sign in (the app sends no emails, so a forgotten password can't be reset yet). Such an account can link Steam later on the Account page, so it can also sign in through Steam and demo imports match it automatically. Five wrong passwords in a row lock the account for 15 minutes (`Lockout:MaxFailedAttempts`, `Lockout:Minutes`). Changing the password signs out every other device.
- **Sessions:** you stay logged in for two weeks of use. The app holds a short-lived access token and swaps it for a new one in the background when it runs out, using a refresh cookie that page scripts can't read. Logging out ends the session on the server too. If a stolen refresh token is used, the whole session is ended. Sign-in, sign-up and invite links are rate limited.
- **Teams:** create up to 3 teams you own and switch between all the teams you're in.
- **Roles:** every member is a Captain, Officer, Player or Coach. A team has one Captain and any number of Officers and Coaches, who have the same rights as the Captain: they invite players, record matches and manage the calendar. Coaches don't play, so they can't be put in a lineup and have no player statistics.
- **Ownership:** each team has one Owner, who also has a role. Whoever creates a team is its Owner and Captain. Only the Owner manages roles, removes players, transfers ownership (only to an Officer or a Coach) and deletes the team.
- **Leaving:** any member except the Owner can leave a team. The Owner transfers ownership or deletes the team first.
- **Invites:** a manager makes an invite link and sends it to the player any way they like (Discord, Steam chat...). The first person who opens it and signs in joins as a Player. A link works once and expires after 72 hours; unused links can be canceled from the Team roster. Only a hash of the link is stored, so it can't be shown again later.
- **Trying it out:** "Try it without signing in" on the sign-in page opens a sample team with players, matches, strats and a calendar, and a short tour. Changes stay in that browser tab and are gone after a reload.
- **First steps:** a new team's dashboard lists what to do first (invite players, link Steam, add a match or event). Each step ticks itself off, and the list can be hidden.
- **Notifications:** the bell lists availability reminders, new, moved and cancelled events and matches, results, and lineups you were put in, with a count of what's new. Opening one marks it read and goes to its page; they can be marked read all at once or dismissed. The Account page turns each kind on or off. Notifications about a team you left aren't shown.
- **Dashboard:** win rate, member count, recent results and upcoming matches for the selected team.
- **Matches:** schedule or record matches with opponent, tournament, format (Bo1/Bo2/Bo3/Bo5), maps in play order, score and notes. Filter by upcoming, needs result or results. Any match can be edited later: a scheduled match whose time has passed shows "Needs result" with an **Add result** button, and results can be corrected or a match cancelled. If someone else saved the match after you opened it, your save is refused instead of overwriting theirs.
- **Opponents:** a tab on the Matches page with every team played or scheduled: the record against them, the last 5 results, how each map went, and scouting notes. Opponents are made from the names on matches, whether typed in, from a demo or from a linked calendar, ignoring case and spaces; names like "TBD" don't count. The Owner, Captain, Officers and Coaches write the notes, rename an opponent, and merge two that are the same team. The old name keeps meaning the same opponent, unless it's taken off again.
- **Lineups:** the Owner, Captain, Officers and Coaches record who played each match from the Lineup dialog on the Matches page, with an optional free-text role and whether they played or sat on the bench. The match list shows each lineup.
- **Player ratings:** when adding a finished match, tick who played and optionally give each a rating from 0.01 to 99.99 (a comma works as the decimal point). Ratings can be added or corrected later in a match's lineup, only for players who played in a finished match.
- **Player stats per match:** the Lineup dialog of a finished match also takes each player's kills, deaths, assists, ADR and HS% for the whole match. Every value is optional.
- **Demo import:** adding a match, or the result of a scheduled one, starts with its CS2 demo (.dem, or a .gz, .bz2 or .zip holding one, up to 1 GB). The importer checks what was read and confirms it, or fixes the side, the players or the coaches. A series takes one demo per map and is saved in one go, and a demo can go to a match that is still waiting for its result. Without a demo, the match is typed in by hand, and a demo can be imported later from its details. The demo is read in the browser and never uploaded; only its scoreboard and round results are sent. The map score and halves, each linked player's kills, deaths, assists, ADR and HS%, opening kills and first deaths, and the coaches are saved, along with who won each round and which side lost a player first. Players are matched to the roster by their linked Steam account and can be linked or left out by hand. A series adds up the stats of its imported maps, and the same demo can only be imported once per team. Stats typed in by hand are replaced; ratings stay.
- **Coaches per match:** a match records which coaches were there, team members or people from outside the team, filled in from a demo or by hand.
- **Match details:** every member can open a match's details from the Matches page: result, maps, notes, and a scoreboard of the players who played (K, D, A, +/-, K/D, ADR, HS%, rating) with the team's totals.
- **After the first kill:** a card on the Statistics tab with the round win rate in rounds the team got the first kill (5v4) and lost a player first (4v5), for both sides, T and CT, per map, plus each player's opening kills, first deaths and opening success. It counts imported demos only; a demo imported before round results were read counts once it is imported again.
- **Player statistics:** a section of the Statistics tab with each player's matches played, win rate, K/D, average ADR and HS%, and their rating average, form (last 5 rated matches), best and worst. Filters: match type (the tab's switch), period, map and a minimum number of matches played. Columns sort; a player without a value goes last.
- **Calendar:** plan praccs, official matches, VOD reviews and more in month, week, day and agenda views.
  - **Event types:** each team picks its own. New teams start with Pracc, Official Match, VOD Review, Theory and Other; Scrim, Recorded Match, Break, Warmup and Meet can be added, as can custom types. Types can be renamed, recoloured and removed. Removing a type keeps its events and moves them to Other, which every team always has and which can't be changed.
  - **Recorded matches:** with the Recorded Match type on, matches from the Matches page show on the calendar, and one that starts during a Scrim or Official Match event takes that event's place.
  - **Off days:** a day marked off is grayed out and no events can be added to it. Events already on it show as cancelled and come back if the day is unmarked.
  - **Import a calendar, once:** for a team moving over for good. Copies another calendar in, past and future, from a Google Calendar export (the .zip, or one .ics from it), any .ics file, or a calendar link read once. A file is read in the browser and only the events are sent. Repeating events become one event per time they happen (up to a year ahead when they never end), moved or cancelled ones included, and times keep their original time zone. Events go under an Imported type that can be renamed; events longer than 14 days are left out. Importing the same calendar again only adds what's new.
  - **Keep a calendar in sync:** for a calendar the team keeps using, such as a Pracc.com match calendar or a Google Calendar's secret iCal address. The Owner, Captain, Officers and Coaches link it once and pick the event type its events get, and whether each upcoming event also adds a scheduled scrim on the Matches page. The link is read again when someone opens the calendar, at most every 15 minutes, so there's no background job: new events are added, changed ones updated, and upcoming ones that disappeared are removed (their scheduled match is marked cancelled). Past events stay as history. Pracc.com's link only holds upcoming matches, so ones played before linking aren't added; a linked calendar with nothing coming up says so. Synced events can only be changed in the original calendar; unlinking keeps them as normal events or removes them. A team can link up to 5 calendars. Links work like passwords, so they're stored encrypted, never sent back to the app and never logged, and they're only fetched over https from public addresses, with a 1 MB and 15 second limit, and the server reads at most two calendars at the same time.
  - **On your phone:** each player can make a private calendar link on the Account page and subscribe to it from Google Calendar, Apple Calendar or Outlook. It shows the events and matches of every team they're in, and can be replaced or turned off at any time.
- **Availability (When2Play):** each member paints when they can play, When2Meet style, in half hours. A usual week repeats every week, and any date can be changed on its own and reset later. Times are saved in the member's time zone, so they stay put across daylight saving changes and teammates abroad see them at the right moment. The Team view is a heatmap of how many players are free, with who is free at each half hour and the week's lineup windows. Coaches can fill theirs in but don't count.
  - **Reminders:** every player (not coaches) who hasn't filled in the coming week gets a reminder in the notification bell from Friday noon in their own time zone. Filling in means a usual week with free time, or any changed day in that week. The Owner, Captain, Officers and Coaches can also remind the players missing the week shown on the Team view with **Remind players**, at most once every 12 hours per team and week; the button shows when the last reminder went out and who sent it.
  - **On the calendar:** whenever 5 players are free together, week and day views shade that time and month view tags the day. Off days show none. The Owner, Captain, Officers and Coaches can click a month tag to plan an event in that window.
- **Map pool:** every member rates each map's T and CT side from 1 to 10 (one decimal). Each player only edits their own column, and anyone can sort the table; the sort is kept in the browser. A member's ratings are removed when they leave the team.
- **Stratbook:** the team's strats, split by map and by T and CT side. Each one has a round type, a name, what each of the side's five positions does, a description, a link (a video, for example) and a status, Not ready or Ready. The Owner, Captain, Officers and Coaches write strats straight into the table: each cell saves when you leave it, Enter goes down a row and Esc undoes what you typed. T and CT each have their own five positions, which the same managers rename for the whole team and assign players to, and add custom round types next to the premade Setround, Forcebuy, Pistol, Antieco and Setup; a type that strats still use can't be removed. Every member reads the strats and can add notes, and deletes their own; the same managers can delete anyone's. Two people can edit different cells of one strat at the same time; if both change the same cell, you choose which text stays. The **Cheat sheet** tab is for during a match: it opens on the position you're assigned to on that side and lists only what that position does in each strat of the map and side, grouped by round type. Opening a strat shows everything else. You can look at another position too, to stand in for someone; without an assignment you pick one yourself, and the browser remembers it.
- **Feedback:** a small form (top bar on desktop, Account page on every screen size) sends a message of up to 1,000 characters straight to the site's admin, at most 5 an hour and 10 a day per user. The admin reads them on an inbox page nobody else can open; the admin is set by SteamID64 in configuration (`Feedback:AdminSteamId`), never in the code.
- **Usage page:** the same admin can see totals: accounts, sign-ups per day or week, teams, teams active in the last 7 and 30 days, and imported demos. A team is active when someone adds an event, a match or a demo, or changes their availability; what a linked calendar adds on its own doesn't count.
- **Limits:** a team can hold up to 2,000 matches, 5,000 calendar events, 1,000 off days and 1,000 strats, far more than a real team uses, so one team can't fill the database for everyone. A signed-in user can make 60 changes a minute; saving availability and map pool ratings doesn't count.
- **Waking up:** when the server has been asleep, a loading screen shows while it starts instead of a broken page, and requests that were waiting go through once it's up. If it doesn't come up within 3 minutes, the screen offers **Try again**.
- **Your data:** the Account page downloads everything stored about you as a JSON file, and deletes your account. An Owner transfers ownership or deletes their teams first. A deleted account's match stats stay in its teams' history as "Deleted player", its unused invite links are canceled, and its access token stops working straight away. Its notes on strats are deleted. Nobody else can pick "Deleted player" as a display name. The privacy page at /privacy is open without signing in.
- **Steam:** signing in through Steam (OpenID) proves the account is yours; Roster Sensei never sees the Steam password. One Steam account is one Roster Sensei account, so a Steam account that already has its own can't be linked to another one. The Team roster shows each member's Steam name and avatar and links to their profile. A sign-in can only be finished in the browser that started it (a short-lived cookie holds a key the server checks), so nobody can trick someone else into signing in as them.
- **Changelog:** a Changelog page (sidebar, and the Account page on phones) lists what changed in each version, and the version is shown at the bottom of the sidebar. The first time someone opens the app after an update, a "What's new" popup shows that version's changes once. Versions follow semantic versioning: a fix bumps the last number, new features the middle one, and anything before 1.0.0 is a beta. A release is a new entry at the top of `RosterSensei.Client/src/lib/changelog.ts`; the app takes its version from there.

## Tech stack

| Layer | Technology |
| --- | --- |
| Backend | ASP.NET Core 10 Web API, Entity Framework Core 10, PostgreSQL |
| Auth | ASP.NET Core Identity, JWT bearer tokens, rotating refresh tokens in an HttpOnly cookie |
| Validation | FluentValidation, applied by a global action filter |
| Frontend | React 19, TypeScript, Vite, Tailwind CSS 4, React Router 7, Axios |
| Demo reader | Go ([demoinfocs-golang](https://github.com/markus-wa/demoinfocs-golang)) compiled to WebAssembly, run in a Web Worker |
| Hosting | Cloudflare Pages (website and `/api` proxy), Render (API, Docker), Neon (PostgreSQL) |
| Tests and CI | xUnit, Playwright, axe, GitHub Actions |

## Project structure

The backend follows Clean Architecture: dependencies point inward, so the domain knows nothing about the database or the web.

Everything with a lifecycle (invites, roles and ownership, match status, the session, loading and saving in the UI) is listed with its states and rules in [docs/state-machines.md](docs/state-machines.md).

```
RosterSensei.Domain            Entities and enums (Team, TeamMember, TeamInvite, Match, ...)
RosterSensei.Application       DTOs, services, validators, repository interfaces
RosterSensei.Infrastructure    EF Core DbContext, migrations, repositories, Identity
RosterSensei.Api               Controllers, validation filter, exception handler, startup
RosterSensei.Client            React frontend
RosterSensei.DemoReader        Go demo reader, built to WebAssembly for the browser
RosterSensei.Tests             xUnit tests for the services and the HTTP API, run against an in-memory SQLite database
```

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22.12 or newer
- PostgreSQL 16 or newer. The default connection string points at `localhost:5432`, database `rostersensei`, user `postgres`, with the password set in user secrets (see below). The quickest way to get one:

  ```bash
  docker run -d --name rostersensei-db -p 5432:5432 -e POSTGRES_PASSWORD=<password> postgres:17
  ```
- The EF Core CLI, for applying migrations: `dotnet tool install --global dotnet-ef`

### 1. Configure the API

The JWT signing key is not committed. Set one of at least 32 characters with user secrets:

```bash
dotnet user-secrets set "Jwt:Key" "<at least 32 random characters>" --project RosterSensei.Api
```

The database password goes in user secrets as part of the full connection string:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=rostersensei;Username=postgres;Password=<password>;Maximum Pool Size=20" --project RosterSensei.Api
```

`Maximum Pool Size` caps the connections one API instance opens. Postgres allows 100 by default, so 20 leaves room for migrations, backups and a second instance during a deploy.

The API only accepts browser requests from origins listed under `Cors:AllowedOrigins`. In Development that's `http://localhost:5173`, the Vite dev server (see `appsettings.Development.json`). Steam sign-in only returns users to these origins too, so add your production frontend there.

Steam names and avatars on the roster come from public Steam Community profiles, so no Steam Web API key is needed. They're stored with each user: looked up right after a Steam sign-in, then refreshed once a week by a background job in the API (it checks every 15 minutes for accounts that are due). Rosters never wait on Steam. If Steam is down or rate-limits the API, the old name and avatar stay and the job tries that account again a day later. A player's display name is always the one they set; the Steam name is shown next to it on the roster.

Logging in returns an access token (15 minutes, `Jwt:AccessTokenMinutes`) and sets the refresh token as an HttpOnly, Secure cookie sent only to `/api/Auth`. Each refresh replaces it (`RefreshTokens:Days`, 14 days from the last use); only a hash is stored, in table `RefreshTokens`, and expired ones are deleted hourly. In Development the cookie is `SameSite=None`, because the Vite dev server (`http://localhost:5173`) and the API (`https://localhost:7185`) count as different sites. Elsewhere it's `Strict` by default (`RefreshTokens:CookieSameSite`).

Another background job sends the weekly availability reminders (it checks every 15 minutes for players whose Friday noon has passed) and deletes old notifications: read or dismissed ones after 30 days, any after 90. Each weekly reminder has a key that is unique per player, team and week in the database, so a restart or a second API instance never sends it twice.

Starting a Steam sign-in stores nothing: the return URL carries a state that is valid for 10 minutes, encrypted with the Data Protection keys from the database, so a sign-in survives an API restart and works with more than one API instance. Once Steam confirms a sign-in, it's recorded in table `UsedSteamSignIns` until it expires, so the same reply can't be used twice.

### 2. Create the database

Restore the NuGet packages first, because `dotnet ef` fails on a fresh clone without them:

```bash
dotnet restore
dotnet ef database update --project RosterSensei.Infrastructure --startup-project RosterSensei.Api
```

### 3. Run the API

```bash
dotnet run --project RosterSensei.Api --launch-profile https
```

The API listens on `https://localhost:7185`, and Swagger UI is at `/swagger` in Development. The browser only accepts that address once the development certificate is trusted: run `dotnet dev-certs https --trust` once. In Visual Studio, set `RosterSensei.Api` as the startup project and press F5.

### 4. Run the frontend

```bash
cd RosterSensei.Client
npm install
npm run dev
```

Open http://localhost:5173. The frontend calls `https://localhost:7185/api` by default. To point it elsewhere, copy `.env.example` to `.env.local` and set `VITE_API_BASE_URL`.

### Running in production

Everything here is set through configuration (environment variables like `Jwt__Key` work too). See [Deploying](#deploying) below for the free hosting setup and for running everything on one server with Docker.

- **Startup checks:** in Production the API refuses to start if `Jwt:Key` is missing or shorter than 32 bytes, `Cors:AllowedOrigins` is empty or lists anything but https origins, `MasterTester:Enabled` is true, `TrustedProxy:Secret` is set but shorter than 32 bytes, or `RefreshTokens:CookieSameSite` isn't Strict, Lax or None. The error lists every problem at once.
- **HTTPS:** Production redirects plain HTTP to HTTPS and sends HSTS (`Hsts:MaxAgeDays`, 365 by default). Health checks are never redirected, so a load balancer can probe over HTTP.
- **Refresh cookie:** keep `RefreshTokens:CookieSameSite` at `Strict` when the frontend and the API share a site (`app.example.com` and `api.example.com`). If they're on different sites, set it to `None`; some browsers block such cookies, so the same site is the better choice.
- **Behind the Cloudflare Pages proxy:** set `TrustedProxy:Secret` (see [Deploying](#deploying)).
- **Behind another proxy:** set `ForwardedHeaders:Enabled` to true and list the proxy under `ForwardedHeaders:KnownProxies` (IP addresses) or `ForwardedHeaders:KnownNetworks` (CIDR ranges). Without that, rate limits and logs see the proxy's address instead of the user's, and the HTTPS redirect can't tell the original scheme.
- **Rate limits:** set under `RateLimiting` in `appsettings.json`, each a number of requests per window: Steam sign-in 20 per 10 minutes (starting and finishing share the count, so that's 10 sign-ins), password sign-in and password changes 10 a minute and sign-up 5 an hour per IP address, refresh and logout 30 a minute per IP address (IPv6 addresses count per /64); making and opening invite links 30 a minute per user; feedback 5 an hour per user; other changes by a signed-in user 60 a minute; and 600 a minute per IP address for everything else. A request over the limit gets 429 with a `Retry-After` header. The counts are kept in memory, so they reset when the API restarts and with several API instances each counts on its own.
- **Request size:** request bodies can be up to 1 MB, or 2 MB for a calendar import. Anything larger gets 413.
- **Health checks:** `GET /health` answers 200 while the API runs; `GET /health/ready` also checks the database and answers 503 when it can't be reached. Neither needs a token, but with `TrustedProxy:Secret` set, `/health/ready` answers 404 without that secret, so nobody can keep the database awake by calling it.
- **Logs:** one line per request with method, path, status, time taken and user. Outside Development they're written to the console as JSON. Every request has a correlation ID: the caller's `X-Correlation-ID` header if it sends a sane one, otherwise a new one. It's returned in the same header, written with every log line of the request, and included in error responses as `correlationId`.
- **Security headers:** every response has `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy` and a Content Security Policy that allows nothing, since the API only returns JSON. Swagger UI in Development gets a looser one so it still works. These cover the API only; the frontend's host needs its own.

### Deploying

The live site runs on free tiers with nothing to patch or secure by hand: the API on a Render free web service (Docker image from GitHub Container Registry), Postgres on Neon, and the website on Cloudflare Pages. A Pages Function (`deploy/cloudflare/functions/api/[[path]].js`) passes `/api/*` on to Render, so the site and the API share one address and the refresh cookie stays `SameSite=Strict`. The function adds a shared secret and the visitor's IP; with `TrustedProxy:Secret` set, the API answers 404 to anything without that secret (except `/health`, which doesn't touch the database), so nobody can go around the proxy or choose their own IP for the rate limits.

Render's free service sleeps after 15 minutes without requests and takes about a minute to wake on the next one. The background jobs (Steam profile refresh, availability reminders, token cleanup) only run while it's awake, so they don't keep Neon's compute running either; they catch up within a few minutes of the next visit. Reminders are in-app only, so nobody misses one.

Render settings (environment variables on the service):

| Variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Neon's **pooled** host (`-pooler`): `Host=<ep-...-pooler.region.aws.neon.tech>;Database=<db>;Username=<user>;Password=<password>;SSL Mode=Require;Maximum Pool Size=5;Connection Idle Lifetime=60;No Reset On Close=true` |
| `Jwt__Key` | at least 32 random characters |
| `Cors__AllowedOrigins__0` | `https://<pages project>.pages.dev` |
| `TrustedProxy__Secret` | at least 32 random characters, the same as the `PROXY_SECRET` repository secret |
| `PORT` | `8080` |
| `Sentry__Dsn` | optional, the DSN of the API's Sentry project |
| `Feedback__AdminSteamId` | SteamID64 of the account that reads feedback and sees the usage page (optional; empty means nobody) |

Health check path: `/health`. Neon's pooler (PgBouncer in transaction mode) is fine for this app: it uses no session settings, advisory locks or SQL-level `PREPARE`. A small pool is enough, since one instance serves a small group, and idle connections close after a minute so Neon can scale to zero. Keep the Neon compute size fixed at 0.25 CU so the free compute hours last the month.

The `Deploy` workflow (`.github/workflows/deploy.yml`) runs after CI passes on `master`, or by hand from the Actions tab. It builds the API image for `linux/amd64` and pushes it to GitHub Container Registry tagged with the commit, applies migrations to Neon with the image's `efbundle` (over the direct, non-pooled host), triggers Render's deploy hook with that image, then builds the website and uploads it with the proxy function to Cloudflare Pages. It reads the repository variables `PAGES_PROJECT` and `API_ORIGIN` and the secrets `DATABASE_URL`, `RENDER_DEPLOY_HOOK`, `PROXY_SECRET`, `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`, and is skipped while `PAGES_PROJECT` isn't set. The `roster-sensei-api` package on GitHub is public so Render can pull it without credentials. To roll back, open an older `Deploy` run on the Actions tab and choose **Re-run all jobs** (GitHub allows it for 30 days): it builds and deploys that run's commit again. The database stays on the newer schema, so first check that the migrations in between are ones the older API can work with.

Crash reports go to Sentry (free plan) when a DSN is set: `Sentry__Dsn` on Render for the API, and the repository variable `SENTRY_DSN_WEB` for the website, which is baked in at build time and also added to the site's `connect-src`. Only errors are sent, no performance tracing, session replay or visit counts. Reports carry no user, IP, cookies, headers, query strings or request bodies, and long IDs in website paths are masked. API reports are tagged with the request's correlation ID, so they can be matched with Render's logs. Sentry works out a rough location from the sender's IP address, so each Sentry project needs the data scrubbing rule `[Remove] [Anything] from [$user.geo.**]`. Without a DSN nothing is sent.
#### Backups

The `Database backup` workflow (`.github/workflows/database-backup.yml`) runs every night at 02:17 UTC, and by hand from the Actions tab. It runs `pg_dump` against Neon, encrypts the dump with GnuPG (AES-256) using the `BACKUP_PASSPHRASE` secret and keeps it as a workflow artifact for 90 days. The repository is public, so anyone signed in to GitHub can download the artifacts; they are only readable with the passphrase, which is also kept outside GitHub. One run takes a minute or two of Neon compute. GitHub turns off scheduled workflows after 60 days without a commit, so if the repository goes quiet, re-enable the workflow on the Actions tab.

The `Database restore` workflow puts a backup back into the live database. Run it from the Actions tab with the backup's run ID (the number at the end of that run's address, or empty for the latest backup) and `RESTORE` typed in the confirm box. It first saves the current database as a `before-restore-...` artifact, then restores in one transaction, so a failed restore changes nothing. To undo a restore, run the workflow again with the run ID of that restore.

A backup from before the newest migrations brings the older tables back too, and the run ends with a warning. Run the `Deploy` workflow by hand right after it: it applies the missing migrations. Until then, parts of the site fail.

To restore on your own machine instead (needs `gpg` and the Postgres 17 client tools):

```bash
gpg -o backup.dump -d roster-sensei-db-<date>.dump.gpg          # asks for the passphrase
pg_restore --schema=public --no-owner --no-acl --file=backup.sql backup.dump &&
  psql --single-transaction --set=ON_ERROR_STOP=1 --file=deploy/empty-database.sql --file=backup.sql "<postgres:// URL>"
```

This replaces everything in that database. `backup.dump` and `backup.sql` are not encrypted, so delete them afterwards.

Neon also keeps its own short history (a few hours on the free plan) for undoing a mistake made in the last moments.

#### Self-hosting on one server

The `deploy` folder holds a Docker Compose stack for one server: Caddy serves the website and passes `/api` and `/health` to the API, and Postgres runs next to it with no published port. Site and API share one address, so the refresh cookie stays `SameSite=Strict`.

| File | What it is |
| --- | --- |
| `api.Dockerfile` | The API, plus `efbundle`, an EF migration bundle that applies missing migrations and exits |
| `web.Dockerfile` | The Vite build (with `VITE_API_BASE_URL=/api` and `VITE_SITE_URL` from the `SITE_URL` build argument) inside a Caddy image |
| `web/Caddyfile` | HTTPS from Let's Encrypt, the routes, caching, and the site's security headers. `web/csp.mjs` builds the Content-Security-Policy, allowing the inline theme script by its hash |
| `docker-compose.yml` | Caddy, API and Postgres. The API trusts `X-Forwarded-For` only from Caddy's fixed address, so rate limits see each visitor's own IP |
| `.env.example` | Settings and secrets for the server's `.env` |
| `deploy.sh` | Pulls an image tag, runs `efbundle`, then restarts the containers. If the pull or a migration fails, the running version stays up |
| `backup.sh`, `restore.sh` | Nightly `pg_dump` (last 7 kept, optionally copied to an Object Storage bucket) and restoring one. After restoring a dump from before the last update, run `./deploy.sh <tag>` to apply the missing migrations |
| `empty-database.sql` | Clears the old tables during a restore. `restore.sh` and the `Database restore` workflow use it |

Both images are built for the server's CPU from any machine, for example for an ARM server:

```bash
docker buildx build --platform linux/arm64 -f deploy/api.Dockerfile -t ghcr.io/adnan-jasarevic/roster-sensei-api:<tag> .
docker buildx build --platform linux/arm64 -f deploy/web.Dockerfile --build-arg SITE_URL=https://<site address> -t ghcr.io/adnan-jasarevic/roster-sensei-web:<tag> .
```

On the server, `/opt/rostersensei` holds `docker-compose.yml`, the three scripts, `empty-database.sql` and `.env` (readable by its owner only). `./deploy.sh <tag>` rolls the stack to that tag. Ports 80 and 443 must be open; Postgres is only reachable from the API.

One-time server setup, as the user that runs the stack (it needs to be in the `docker` group):

```bash
sudo install -d -o "$USER" -m 700 /opt/rostersensei
cp deploy/.env.example /opt/rostersensei/.env && chmod 600 /opt/rostersensei/.env   # then fill it in
(crontab -l 2>/dev/null; echo '15 3 * * * /opt/rostersensei/backup.sh >> /opt/rostersensei/backups/backup.log 2>&1') | crontab -
```

On a server, the `TrustedProxy` setting stays empty; Caddy plays that part with `ForwardedHeaders`.

### Master tester tools (development only)

A master tester account gets a **Tester** button in the corner of every page. It creates a full team in one click (made-up players, matches with maps and lineups, calendar events, off days, availability and map pool ratings), fills any single section of the selected team, and sends sample availability reminders to the bell. Availability is only ever made up for the made-up players, never for the tester, so the heatmap and the calendar's free-time bands fill in without five real accounts. Each section can be filled with **Add**, which keeps what's there, or **Replace**, which clears it first. Replace only works on teams the tester owns.

The tools are only switched on in Development (`MasterTester:Enabled` in `appsettings.Development.json`) and always off in every other environment. Testers are listed by SteamID64 in user-secrets, never in the code, and only count once they've signed in through Steam:

```bash
dotnet user-secrets set "MasterTester:SteamIds:0" "<your SteamID64>" --project RosterSensei.Api
```

For everyone else, the endpoints under `/api/master-tester` answer 404. Made-up players are found again by their `@rostersensei.test` emails (real accounts can't sign up with that domain) and have no password or verified Steam account, so nobody can sign in as them. An older account on that domain that has a password is never used as a made-up player.

## Tests and CI

The backend tests run the real services and repositories against an in-memory SQLite database, so they need no database server:

```bash
dotnet test RosterSensei.Tests
```

To run the same tests on Postgres, set `TEST_POSTGRES` to a connection string without a database name. Each test class then gets its own database on that server, deleted afterwards:

```bash
TEST_POSTGRES="Host=localhost;Username=postgres;Password=<password>" dotnet test RosterSensei.Tests
```

They cover team membership, invites, roles and permissions, ownership transfer, leaving and deleting teams, Steam sign-in, invite links, match lineups, availability reminders and notifications, and refresh token rotation and reuse. The tests in `RosterSensei.Tests/Api` also start the whole API in memory and call it over HTTP, to check Steam sign-in, password sign-up and sign-in, the lockout, linking Steam, the refresh cookie, logout, JWT validation, request validation, the status codes errors map to, rate limits, health checks, correlation IDs, security headers, and the Production HTTPS redirect and startup checks. Rate limits are off in these tests except in `RateLimitApiTests`, which switches them on with small limits.

The frontend has browser tests (Playwright and axe) that run the production build against a mocked API, so they need no backend either:

```bash
cd RosterSensei.Client
npx playwright install chromium   # once
npm run test:e2e
```

They cover logging in, refreshing an expired session (one refresh for requests that fail together, and logging out when it's refused), the notification bell and reminding players, modal and menu focus, switching teams, loading, empty and error states, what each role can do, the Add Match request, and accessibility scans in both themes.

GitHub Actions runs on every pull request and on every push to `master`: it builds the API and runs the tests on Postgres, rebuilds the demo reader and checks it matches the committed file, then lints and builds the frontend and runs its browser tests, and checks that both Docker images build. On pull requests each of these only runs when its own files changed; pushes to `master` run all of them.

### Demo reader

Demos are read in the browser by `RosterSensei.DemoReader`, a small Go program built on [demoinfocs-golang](https://github.com/markus-wa/demoinfocs-golang) and compiled to WebAssembly. It runs in a Web Worker and only parses what the scoreboard needs: the start of the demo and everything after its last full snapshot (GOTV writes one about every minute), so a 400 MB demo takes a few seconds. The worker unpacks .gz and .zip with the browser's own decompression and computes the SHA-256 fingerprint with [hash-wasm](https://github.com/Daninet/hash-wasm) (`sha256.umd.min.js`, v4.13.0). A demo whose last part doesn't hold the damage numbers is read again in full. The build lives in `RosterSensei.Client/public/demo-reader`; after changing the Go code or updating demoinfocs-golang, rebuild it (needs the Go version in `go.mod`) and bump `DEMO_PARSER_VERSION` in `src/lib/demo-reader.ts`:

```bash
./RosterSensei.DemoReader/build.sh
cd RosterSensei.DemoReader && go run ./cmd/native path/to/demo.dem   # prints what a demo holds
```

A demo the browser can't read only shows an error to the person importing it. The `DemoImport:Paused` setting (or the `DemoImport__Paused` environment variable) turns demo import off for every team, for when a CS2 update breaks the demo reader before a fixed release ships. Stats can still be typed in by hand meanwhile.

## Roadmap

Planned features:

- Keeping the last 10 imported demos so they can be downloaded again (Object Storage next to the server)

## License

Copyright (C) 2026 Adnan Jasarevic

Roster Sensei is free software under the [GNU Affero General Public License v3.0](LICENSE) (AGPL-3.0-only). You may use, change and host it, but if other people use your changed version over a network, you have to offer them its source code; the privacy page links to it.

Third-party software and fonts keep their own licenses. The website lists them in `third-party-notices.txt`, written during the build, and in `demo-reader/licenses.txt`, written by the demo reader's `build.sh`. The API's are in [RosterSensei.Api/THIRD-PARTY-NOTICES.txt](RosterSensei.Api/THIRD-PARTY-NOTICES.txt); update it when a NuGet package is added.

Roster Sensei is not affiliated with or endorsed by Valve. Counter-Strike and Steam are trademarks of Valve Corporation.
