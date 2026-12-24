import { useEffect, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { ArrowLeft } from 'lucide-react';
import { Logo } from '../components/brand/logo';
import { hasSession } from '../services/session';

export const CONTACT_EMAIL = 'tauzendgtaw@gmail.com';
/** Whoever runs a changed version has to link to its own source code here: the license asks for it. */
const SOURCE_URL = 'https://github.com/adnan-jasarevic/roster-sensei';
const LAST_UPDATED = '24 December 2026';

function Section({ title, children }: { title: string; children: ReactNode }) {
    return (
        <section className="flex flex-col gap-3">
            <h2 className="text-lg font-bold tracking-tight text-fg">{title}</h2>
            {children}
        </section>
    );
}

const link = (href: string, text: string) => <a href={href} className="font-semibold text-accent-text underline-offset-4 hover:underline">{text}</a>;
const mail = link(`mailto:${CONTACT_EMAIL}`, CONTACT_EMAIL);

// Reachable signed in or out, so it can be read before creating an account.
export default function Privacy() {
    useEffect(() => {
        document.title = 'Privacy · Roster Sensei';
    }, []);

    const back = hasSession() ? { to: '/account', label: 'Back to your account' } : { to: '/login', label: 'Back to sign in' };

    return (
        <div className="min-h-dvh bg-canvas text-fg">
            <main className="mx-auto flex max-w-2xl flex-col gap-8 px-5 py-10 text-sm leading-relaxed text-fg-muted sm:px-8">
                <div className="flex items-center justify-between gap-4">
                    <Logo />
                    <Link to={back.to} className="inline-flex items-center gap-1.5 font-semibold text-accent-text underline-offset-4 hover:underline">
                        <ArrowLeft className="size-4" aria-hidden="true" />
                        {back.label}
                    </Link>
                </div>

                <header>
                    <h1 className="text-3xl font-black tracking-tight text-fg">Privacy</h1>
                    <p className="mt-1 text-fg-subtle">Last updated {LAST_UPDATED}</p>
                </header>

                <p>
                    Roster Sensei is a free hobby project for amateur Counter-Strike 2 teams, run by Adnan Jasarevic.
                    This page explains what it stores about you, why, and what you can do about it.
                    Questions or requests: {mail}.
                </p>

                <Section title="What is stored">
                    <ul className="flex list-disc flex-col gap-2 pl-5">
                        <li><strong className="text-fg">Your account:</strong> your display name and when you signed up. If you use Steam: your Steam ID and the name and avatar from your public Steam profile (refreshed about once a week).</li>
                        <li><strong className="text-fg">If you sign up with a password:</strong> your password, stored only as a one-way hash that can't be turned back into the password, and your email address if you give one. The email is only used to sign in; Roster Sensei never sends you emails and never shows it to your teams.</li>
                        <li><strong className="text-fg">Your teams:</strong> which teams you're in, your role, your positions in the stratbook, when you joined, and which invite link you joined with.</li>
                        <li><strong className="text-fg">What you enter:</strong> your availability and time zone, your map ratings, your notes on strats, and anything you add to matches, the calendar and the stratbook.</li>
                        <li><strong className="text-fg">Feedback you send:</strong> your message, when you sent it and which page you were on. Only Adnan can read it.</li>
                        <li><strong className="text-fg">Match history:</strong> lineups, roles and stats (kills, deaths, assists, ADR, HS%, ratings) that you or your team's managers record, including stats read from imported demos. Demo files are read in your browser and never uploaded; only the scoreboard and round results are sent.</li>
                        <li><strong className="text-fg">Notifications</strong> such as availability reminders and schedule changes, and which kinds you turned off.</li>
                        <li><strong className="text-fg">Your calendar link,</strong> if you make one: a secret address, stored encrypted, that shows your teams' events and matches without signing in. The calendar app you subscribe with (Google, Apple, Microsoft or another) fetches your teams' schedule from it, under that app's own privacy terms. Make a new link or turn it off on the Account page at any time.</li>
                        <li><strong className="text-fg">Technical data:</strong> a sign-in cookie that keeps you signed in, and short-lived server logs of requests (page, time and account ID) used to find bugs and stop abuse. Your IP address is used to rate-limit sign-ins and is not stored. Too many wrong passwords in a row lock the account for a while, so the number of recent wrong tries is kept with it.</li>
                    </ul>
                    <p>There are no ads, no analytics and no tracking cookies. Your data is never sold or shared for marketing.</p>
                </Section>

                <Section title="Why">
                    <p>
                        The data is used only to run Roster Sensei for you and your team: showing your roster, schedule, availability and stats.
                        That is the legal basis under the GDPR (performance of the service you signed up for, Art. 6(1)(b)).
                        Logs and rate limits are kept to keep the service secure (legitimate interest, Art. 6(1)(f)).
                    </p>
                </Section>

                <Section title="Who can see it">
                    <p>
                        Members of your teams see your name, your Steam profile if you linked one, your role, availability, map ratings, notes on strats and match stats.
                        Nobody outside your teams sees them. Adnan can access the database to run and fix the service, and sees totals like the number of sign-ups and active teams.
                    </p>
                </Section>

                <Section title="Where it is kept">
                    <p>Roster Sensei uses these services to run, and they process the data only on its behalf:</p>
                    <ul className="flex list-disc flex-col gap-2 pl-5">
                        <li><strong className="text-fg">Render</strong> runs the server, in Frankfurt, Germany.</li>
                        <li><strong className="text-fg">Neon</strong> hosts the database, in Frankfurt, Germany.</li>
                        <li><strong className="text-fg">Cloudflare</strong> delivers the website through its worldwide network.</li>
                        <li><strong className="text-fg">GitHub</strong> stores encrypted database backups.</li>
                        <li><strong className="text-fg">Sentry</strong> receives crash reports when something breaks. They contain the error and the page or request it happened on, but not your name, IP address, cookies or anything you typed.</li>
                        <li><strong className="text-fg">Steam (Valve)</strong> confirms who you are when you sign in or link Steam. Roster Sensei never sees your Steam password.</li>
                    </ul>
                    <p>Some of these companies are based in the United States and use the EU's standard contractual clauses or the EU-US Data Privacy Framework for transfers.</p>
                </Section>

                <Section title="How long">
                    <p>
                        Your data is kept while you have an account. When you delete your account, your personal data is removed straight away.
                        Match stats you were part of stay in your teams' history, shown as "Deleted player" and no longer linked to you, your email or your Steam account.
                        Notifications your teammates already got about a change you made keep your name until they're deleted: 30 days after they were sent if they were read or dismissed, otherwise after 90 days.
                        Encrypted backups roll over and are gone within 90 days. Server logs are kept for a few days, and crash reports for 30 days.
                    </p>
                </Section>

                <Section title="Your rights">
                    <p>
                        You can get a copy of your data at any time with <strong className="text-fg">Download my data</strong>, and delete your account with <strong className="text-fg">Delete my account</strong>, both on the Account page.
                        You can also ask for your data to be corrected, ask for its use to be limited, or object to it, by emailing {mail}.
                        If you think your data is handled wrongly, you can complain to your local data protection authority.
                    </p>
                </Section>

                <Section title="Open source">
                    <p>
                        Roster Sensei is open source under the {link(`${SOURCE_URL}/blob/master/LICENSE`, 'AGPL-3.0 license')}.
                        You can read {link(SOURCE_URL, 'its source code')} on GitHub, and see {link('/third-party-notices.txt', 'the licenses of the software and fonts it uses')}.
                    </p>
                </Section>

                <Section title="Changes">
                    <p>If this page changes in a way that matters, the date at the top changes too.</p>
                </Section>
            </main>
        </div>
    );
}
