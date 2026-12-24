import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Download, ExternalLink, Gamepad2, KeyRound, LogIn, LogOut, MessageSquarePlus, ShieldAlert, ShieldCheck, Trash2 } from 'lucide-react';
import api from '../services/api';
import { signIn, signOut } from '../services/session';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { readSteamReply } from '../lib/steam-reply';
import {
    type Account as AccountData,
    DISPLAY_NAME_MAX_LENGTH,
    DISPLAY_NAME_MIN_LENGTH,
    type LoginResponse,
    type NotificationSettings,
    PASSWORD_MAX_LENGTH,
    PASSWORD_MIN_LENGTH,
    type SteamSignInStarted,
} from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import FeedbackModal from '../components/feedback-modal';
import CalendarLinkCard from '../components/calendar-link-card';
import { VERSION_LABEL } from '../lib/changelog';
import { cx } from '../lib/cx';
import { Alert, Avatar, Badge, Button, Card, CardHeader, ConfirmDialog, ErrorState, Field, Input, LoadingRegion, PasswordInput, Skeleton, useToast } from '../components/ui';

const loadAccount: ResourceLoader<AccountData> = signal =>
    api.get<AccountData>('/Account', { signal }).then(response => response.data);

export default function Account() {
    const toast = useToast();
    const navigate = useNavigate();
    const [searchParams] = useSearchParams();
    const { data, error, isLoading, isFetching, reload } = useResource(loadAccount, 'Failed to load your account.');

    // The result of the last save. It wins over the loaded data, so a GET that was still in flight
    // when the change was saved can't put the old name back on screen.
    const [saved, setSaved] = useState<AccountData | null>(null);
    const account = saved ?? data;

    // Coming back from Steam after "Link Steam account": finish the link once. The ref survives StrictMode's
    // second effect run, and the reply is single-use on the server, so sending it twice would only show a false error.
    const link = useAction();
    const handledReply = useRef(false);
    useEffect(() => {
        const reply = readSteamReply(searchParams);
        if (!reply || handledReply.current) return;
        handledReply.current = true;
        // Clean the address bar right away, so a reload doesn't resend the reply.
        navigate('/account', { replace: true });

        void link
            .run(() => api.post<AccountData>('/Auth/steam/link/complete', { parameters: reply }), "Couldn't link your Steam account.")
            .then(result => {
                if (!result.ok) return;
                setSaved(result.data.data);
                toast.success('Steam account linked.');
            });
        // Runs for the URL Steam returned to; the other values are stable.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [searchParams]);

    return (
        <PageContainer>
            <PageHeader title="Account" description="Your own settings. They apply in every team you're in." />
            {isLoading ? (
                <Card>
                    <LoadingRegion label="Loading your account" className="space-y-2 px-5 py-4">
                        <Skeleton className="h-4 w-1/3" />
                        <Skeleton className="h-11 w-full" />
                    </LoadingRegion>
                </Card>
            ) : error && !account ? (
                <Card>
                    <ErrorState compact title="Couldn't load your account" message={error} onRetry={reload} retrying={isFetching} />
                </Card>
            ) : account ? (
                <div className="flex flex-col gap-6">
                    {/* Keyed by the saved name, so the field starts over from it after a save or a reload. */}
                    <DisplayNameCard key={account.displayName} account={account} onSaved={setSaved} />
                    <SteamAccountCard account={account} linking={link.isRunning} linkError={link.error} />
                    {account.hasPassword && <PasswordCard account={account} />}
                    <NotificationSettingsCard />
                    <CalendarLinkCard />
                    <SessionsCard account={account} />
                    <YourDataCard />
                    <FeedbackCard />
                </div>
            ) : null}
            {/* Phones have no sidebar, so the version and the changelog live here too. */}
            <p className="mt-8 text-center text-xs text-fg-subtle">
                Roster Sensei {VERSION_LABEL} · <Link to="/changelog" className="font-semibold text-accent-text underline-offset-4 hover:underline">Changelog</Link>
            </p>
        </PageContainer>
    );
}

function DisplayNameCard({ account, onSaved }: { account: AccountData; onSaved: (account: AccountData) => void }) {
    const toast = useToast();
    const save = useAction();
    const [name, setName] = useState(account.displayName);

    const trimmed = name.trim();
    const length = [...trimmed].length;
    const changed = trimmed !== account.displayName;
    const tooShort = length < DISPLAY_NAME_MIN_LENGTH;

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        if (!changed || tooShort) return;
        const result = await save.run(
            () => api.put<AccountData>('/Account/display-name', { displayName: trimmed }),
            'Failed to change your name.',
        );
        if (!result.ok) return;
        onSaved(result.data.data);
        toast.success('Name changed.');
    };

    return (
        <Card>
            <CardHeader
                title="Display name"
                description={account.hasPassword
                    ? 'The name your teammates see on rosters, matches and stats. You also sign in with it.'
                    : 'The name your teammates see on rosters, matches and stats. It starts as your Steam name.'}
            />
            <form onSubmit={handleSubmit} className="flex flex-col gap-3 border-t border-line px-5 py-4 sm:flex-row sm:items-end">
                <Field
                    label="Name"
                    className="flex-1"
                    hint={`${DISPLAY_NAME_MIN_LENGTH} to ${DISPLAY_NAME_MAX_LENGTH} characters. Two people can't use the same name.`}
                >
                    <Input value={name} onChange={e => setName(e.target.value)} maxLength={DISPLAY_NAME_MAX_LENGTH * 2} autoComplete="nickname" required />
                </Field>
                <Button type="submit" disabled={!changed || tooShort} loading={save.isRunning} loadingText="Saving..." className="sm:mb-6">
                    Save name
                </Button>
            </form>
            {save.error && <div className="px-5 pb-4"><Alert tone="danger">{save.error}</Alert></div>}
        </Card>
    );
}

function SteamAccountCard({ account, linking, linkError }: { account: AccountData; linking: boolean; linkError: string | undefined }) {
    const steam = account.steam;
    const start = useAction();

    const handleLink = async () => {
        const returnUrl = `${window.location.origin}/account`;
        const result = await start.run(
            () => api.post<SteamSignInStarted>('/Auth/steam/link', { returnUrl }),
            'Failed to start Steam sign-in.',
        );
        // Leaves the app for steamcommunity.com; Steam sends the user back to returnUrl.
        if (result.ok) window.location.assign(result.data.data.redirectUrl);
    };

    // Linking proves the Steam account is yours; an old pasted ID can be proven the same way.
    const canLink = !steam.steamId || !steam.verified;

    return (
        <Card>
            <CardHeader
                title="Steam account"
                description={steam.steamId
                    ? 'You can sign in with this Steam account, and your team sees its name and profile on the roster. Roster Sensei never sees your Steam password.'
                    : 'Link your Steam account so your team sees your Steam name and avatar, demo imports match you automatically, and you can sign in with Steam. Roster Sensei never sees your Steam password.'}
            />
            <div className="flex flex-col gap-4 border-t border-line px-5 py-4">
                {linkError && <Alert tone="danger">{linkError}</Alert>}
                {start.error && <Alert tone="danger">{start.error}</Alert>}
                {linking ? (
                    <LoadingRegion label="Linking your Steam account" className="space-y-2">
                        <Skeleton className="h-4 w-1/3" />
                        <Skeleton className="h-10 w-full" />
                    </LoadingRegion>
                ) : steam.steamId ? (
                    <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                        <div className="flex min-w-0 items-center gap-3">
                            {steam.avatarUrl ? (
                                <Avatar name={steam.personaName ?? 'Steam'} imageUrl={steam.avatarUrl} />
                            ) : (
                                <span aria-hidden="true" className="flex size-10 shrink-0 items-center justify-center rounded-full bg-accent-soft text-accent-text">
                                    <Gamepad2 className="size-5" />
                                </span>
                            )}
                            <div className="min-w-0">
                                <p className="flex min-w-0 flex-wrap items-center gap-2">
                                    <span className="truncate font-semibold text-fg">{steam.personaName || 'Steam account'}</span>
                                    {steam.verified ? (
                                        <Badge tone="success" icon={<ShieldCheck />}>Verified</Badge>
                                    ) : (
                                        <Badge tone="warning" icon={<ShieldAlert />}>Unverified</Badge>
                                    )}
                                </p>
                                <p className="truncate text-sm text-fg-subtle tabular-nums">SteamID64 <span className="text-fg-muted">{steam.steamId}</span></p>
                            </div>
                        </div>
                        {steam.profileUrl && (
                            <a
                                href={steam.profileUrl}
                                target="_blank"
                                rel="noopener noreferrer"
                                className="inline-flex h-9 shrink-0 items-center gap-1.5 self-start rounded-md border border-line-strong px-3 text-sm font-semibold text-fg hover:bg-hover sm:self-auto pointer-coarse:h-11"
                            >
                                <ExternalLink className="size-4" aria-hidden="true" />
                                Steam profile
                                <span className="sr-only">(opens in a new tab)</span>
                            </a>
                        )}
                    </div>
                ) : (
                    <p className="text-sm text-fg-muted">No Steam account linked. Until you link one, a manager matches you by hand when importing a demo.</p>
                )}
                {canLink && !linking && (
                    <div>
                        <Button
                            variant={steam.steamId ? 'secondary' : 'primary'}
                            onClick={handleLink}
                            loading={start.isRunning}
                            loadingText="Opening Steam..."
                            leftIcon={<LogIn className="size-4" aria-hidden="true" />}
                        >
                            {steam.steamId ? 'Verify with Steam' : 'Link Steam account'}
                        </Button>
                    </div>
                )}
            </div>
        </Card>
    );
}

const loadNotificationSettings: ResourceLoader<NotificationSettings> = signal =>
    api.get<NotificationSettings>('/notifications/settings', { signal }).then(response => response.data);

const NOTIFICATION_OPTIONS: { key: keyof NotificationSettings; label: string; hint: string }[] = [
    { key: 'newSchedule', label: 'New events and matches', hint: 'Something is added to the calendar or a match is scheduled.' },
    { key: 'scheduleChanges', label: 'Moved or cancelled', hint: 'An upcoming event or match changes time or is called off.' },
    { key: 'lineups', label: 'Lineups', hint: "You're put in the lineup for an upcoming match." },
    { key: 'results', label: 'Results', hint: 'A match you play in or coach gets its score.' },
    { key: 'availabilityReminders', label: 'Availability reminders', hint: 'The weekly reminder, and reminders your managers send, to fill in when you can play.' },
];

// Each switch saves on its own. Only the bell is affected: nothing is sent by email or anywhere else.
function NotificationSettingsCard() {
    const { data, error, isLoading, isFetching, reload } = useResource(loadNotificationSettings, 'Failed to load your notification settings.');
    const save = useAction();
    const toast = useToast();
    // The last saved settings win over the loaded ones, like the display name.
    const [saved, setSaved] = useState<NotificationSettings | null>(null);
    const settings = saved ?? data;

    const toggle = async (key: keyof NotificationSettings, on: boolean) => {
        if (!settings) return;
        const next = { ...settings, [key]: on };
        setSaved(next);
        const result = await save.run(
            () => api.put<NotificationSettings>('/notifications/settings', next),
            'Failed to save your notification settings.',
        );
        if (result.ok) {
            setSaved(result.data.data);
            toast.success(on ? 'Notifications turned on.' : 'Notifications turned off.');
        } else if (!result.ignored) {
            setSaved(settings);
        }
    };

    return (
        <Card>
            <CardHeader
                title="Notifications"
                description="Choose what shows up in your bell. It applies in every team you're in, and you're never told about your own changes."
            />
            <div className="border-t border-line">
                {isLoading ? (
                    <LoadingRegion label="Loading your notification settings" className="space-y-3 px-5 py-4">
                        <Skeleton className="h-4 w-1/2" />
                        <Skeleton className="h-4 w-2/3" />
                        <Skeleton className="h-4 w-1/2" />
                    </LoadingRegion>
                ) : error && !settings ? (
                    <ErrorState compact title="Couldn't load your notification settings" message={error} onRetry={reload} retrying={isFetching} />
                ) : settings ? (
                    <fieldset disabled={save.isRunning} aria-busy={save.isRunning} className="min-w-0">
                        <legend className="sr-only">Notifications you get</legend>
                        <ul className="divide-y divide-line">
                            {NOTIFICATION_OPTIONS.map(option => (
                                <li key={option.key}>
                                    <NotificationSwitch
                                        label={option.label}
                                        hint={option.hint}
                                        checked={settings[option.key]}
                                        onChange={on => toggle(option.key, on)}
                                    />
                                </li>
                            ))}
                        </ul>
                        {save.error && <div className="px-5 pb-4"><Alert tone="danger">{save.error}</Alert></div>}
                    </fieldset>
                ) : null}
            </div>
        </Card>
    );
}

// For accounts that sign in with a password. A new password ends every other session, so this device gets a new token.
function PasswordCard({ account }: { account: AccountData }) {
    const toast = useToast();
    const change = useAction();
    const [current, setCurrent] = useState('');
    const [next, setNext] = useState('');
    const [confirm, setConfirm] = useState('');
    const [checked, setChecked] = useState(false);

    const tooShort = [...next].length < PASSWORD_MIN_LENGTH;
    const mismatch = confirm !== next;

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        setChecked(true);
        if (!current || tooShort || mismatch) {
            change.reset();
            return;
        }
        const result = await change.run(
            () => api.post<LoginResponse>('/Auth/password', { currentPassword: current, newPassword: next }),
            'Failed to change your password.',
        );
        if (!result.ok) return;
        signIn(result.data.data.token);
        setCurrent('');
        setNext('');
        setConfirm('');
        setChecked(false);
        toast.success('Password changed. Other devices are signed out.');
    };

    const signInWith = account.email ? <>your name or <span className="font-medium text-fg">{account.email}</span></> : 'your name';

    return (
        <Card>
            <CardHeader title="Password" description={<>You sign in with {signInWith} and your password.</>} />
            <form onSubmit={handleSubmit} noValidate className="flex flex-col gap-4 border-t border-line px-5 py-4">
                {!account.steam.verified && (
                    <Alert tone="warning">
                        A forgotten password can't be reset yet. Link your Steam account above, so you can still sign in if you forget it.
                    </Alert>
                )}
                {change.error && <Alert tone="danger">{change.error}</Alert>}
                {/* Lets password managers tie the new password to the right account. */}
                <input type="text" name="username" autoComplete="username" value={account.email ?? account.displayName} readOnly hidden />
                <Field label="Current password" error={checked && !current ? 'Enter your current password.' : undefined}>
                    <PasswordInput name="current-password" value={current} onChange={e => setCurrent(e.target.value)} maxLength={PASSWORD_MAX_LENGTH} autoComplete="current-password" required />
                </Field>
                <div className="grid gap-4 sm:grid-cols-2">
                    <Field
                        label="New password"
                        hint={`At least ${PASSWORD_MIN_LENGTH} characters.`}
                        error={checked && tooShort ? `The password must be at least ${PASSWORD_MIN_LENGTH} characters long.` : undefined}
                    >
                        <PasswordInput name="new-password" value={next} onChange={e => setNext(e.target.value)} maxLength={PASSWORD_MAX_LENGTH} autoComplete="new-password" required />
                    </Field>
                    <Field label="Confirm new password" error={checked && !tooShort && mismatch ? "The passwords don't match." : undefined}>
                        <PasswordInput name="confirm-password" value={confirm} onChange={e => setConfirm(e.target.value)} maxLength={PASSWORD_MAX_LENGTH} autoComplete="new-password" required />
                    </Field>
                </div>
                <div>
                    <Button
                        type="submit"
                        variant="secondary"
                        loading={change.isRunning}
                        loadingText="Saving..."
                        leftIcon={<KeyRound className="size-4" aria-hidden="true" />}
                    >
                        Change password
                    </Button>
                </div>
            </form>
        </Card>
    );
}

function NotificationSwitch({ label, hint, checked, onChange }: { label: string; hint: string; checked: boolean; onChange: (on: boolean) => void }) {
    return (
        <label className="relative flex cursor-pointer items-center justify-between gap-4 px-5 py-3 hover:bg-hover has-disabled:cursor-wait">
            <span className="min-w-0">
                <span className="block text-sm font-semibold text-fg">{label}</span>
                <span className="block text-sm text-fg-muted">{hint}</span>
            </span>
            <input
                type="checkbox"
                role="switch"
                className="peer sr-only"
                checked={checked}
                onChange={e => onChange(e.target.checked)}
            />
            <span
                aria-hidden="true"
                className={cx(
                    'relative inline-flex h-6 w-11 shrink-0 items-center rounded-full transition-colors duration-150 motion-reduce:transition-none',
                    'peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-(--rs-focus)',
                    checked ? 'bg-accent' : 'bg-line-strong',
                )}
            >
                <span
                    className={cx(
                        'size-5 rounded-full bg-white shadow-sm transition-transform duration-150 motion-reduce:transition-none',
                        checked ? 'translate-x-5.5' : 'translate-x-0.5',
                    )}
                />
            </span>
        </label>
    );
}

// For a lost or shared device: ends the session on every device, this one included.
function SessionsCard({ account }: { account: AccountData }) {
    const signOutAll = useAction();
    const [isConfirmOpen, setIsConfirmOpen] = useState(false);

    const handleConfirm = async () => {
        const result = await signOutAll.run(() => api.post('/Auth/logout-everywhere'), 'Failed to sign out everywhere.');
        if (!result.ok) return;
        signOut();
        window.location.assign('/login');
    };

    return (
        <Card>
            <CardHeader
                title="Signed-in devices"
                description="You stay signed in on each device for up to 14 days. Lost a phone, or signed in on someone else's computer? Sign out everywhere."
            />
            <div className="border-t border-line px-5 py-4">
                <Button
                    variant="secondary"
                    onClick={() => { signOutAll.reset(); setIsConfirmOpen(true); }}
                    leftIcon={<LogOut className="size-4" aria-hidden="true" />}
                >
                    Sign out everywhere
                </Button>
            </div>

            <ConfirmDialog
                open={isConfirmOpen}
                onClose={() => setIsConfirmOpen(false)}
                onConfirm={handleConfirm}
                title="Sign out everywhere"
                confirmLabel="Sign out everywhere"
                busyLabel="Signing out..."
                busy={signOutAll.isRunning}
                error={signOutAll.error}
            >
                This signs you out on every device, this one too. Other devices are signed out within 15 minutes.
                {account.hasPassword
                    ? account.steam.verified ? ' You can sign back in with your password or with Steam any time.' : ' You can sign back in with your password any time.'
                    : ' You can sign back in with Steam any time.'}
            </ConfirmDialog>
        </Card>
    );
}

function YourDataCard() {
    const toast = useToast();
    const download = useAction();
    const remove = useAction();
    const [isDeleteOpen, setIsDeleteOpen] = useState(false);

    const handleDownload = async () => {
        const result = await download.run(() => api.get<unknown>('/account/data'), 'Failed to download your data.');
        if (!result.ok) return;
        const blob = new Blob([JSON.stringify(result.data.data, null, 2)], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = `roster-sensei-data-${new Date().toISOString().slice(0, 10)}.json`;
        link.click();
        // Revoked on the next tick, once the browser has started the download.
        setTimeout(() => URL.revokeObjectURL(url), 0);
        toast.success('Your data was downloaded.');
    };

    const handleDelete = async () => {
        const result = await remove.run(() => api.delete('/account'), 'Failed to delete your account.');
        if (!result.ok) return;
        signOut();
        window.location.assign('/login');
    };

    return (
        <Card>
            <CardHeader
                title="Your data"
                description={<>Download a copy of everything Roster Sensei stores about you, or delete your account. See the <Link to="/privacy" className="font-semibold text-accent-text underline-offset-4 hover:underline">privacy page</Link> for details.</>}
            />
            <div className="flex flex-col gap-4 border-t border-line px-5 py-4">
                {download.error && <Alert tone="danger">{download.error}</Alert>}
                <div className="flex flex-wrap gap-2">
                    <Button
                        variant="secondary"
                        onClick={handleDownload}
                        loading={download.isRunning}
                        loadingText="Preparing..."
                        leftIcon={<Download className="size-4" aria-hidden="true" />}
                    >
                        Download my data
                    </Button>
                    <Button
                        variant="danger"
                        onClick={() => { remove.reset(); setIsDeleteOpen(true); }}
                        leftIcon={<Trash2 className="size-4" aria-hidden="true" />}
                    >
                        Delete my account
                    </Button>
                </div>
            </div>

            <ConfirmDialog
                open={isDeleteOpen}
                onClose={() => setIsDeleteOpen(false)}
                onConfirm={handleDelete}
                title="Delete my account"
                confirmLabel="Delete my account"
                busyLabel="Deleting..."
                busy={remove.isRunning}
                error={remove.error}
                confirmationText="DELETE"
            >
                This permanently deletes your account, your team memberships, your availability, your map ratings, your notes on strats, your notifications and the feedback you sent.
                Your match stats stay with your teams' history, shown as "Deleted player". If you own a team, transfer ownership or delete the team first.
                This cannot be undone.
            </ConfirmDialog>
        </Card>
    );
}

function FeedbackCard() {
    const [open, setOpen] = useState(false);
    const buttonRef = useRef<HTMLButtonElement>(null);

    return (
        <Card>
            <CardHeader title="Feedback" description="Found a bug or have an idea? Send it straight to the developer." />
            <div className="border-t border-line px-5 py-4">
                <Button ref={buttonRef} variant="secondary" onClick={() => setOpen(true)} leftIcon={<MessageSquarePlus className="size-4" aria-hidden="true" />}>
                    Send feedback
                </Button>
            </div>
            <FeedbackModal open={open} onClose={() => setOpen(false)} returnFocusRef={buttonRef} />
        </Card>
    );
}
