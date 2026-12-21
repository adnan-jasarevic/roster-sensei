import { useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { Download, ExternalLink, Gamepad2, LogOut, MessageSquarePlus, ShieldAlert, ShieldCheck, Trash2 } from 'lucide-react';
import api from '../services/api';
import { signOut } from '../services/session';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { type Account as AccountData, DISPLAY_NAME_MAX_LENGTH, DISPLAY_NAME_MIN_LENGTH } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import FeedbackModal from '../components/feedback-modal';
import { VERSION_LABEL } from '../lib/changelog';
import { Alert, Avatar, Badge, Button, Card, CardHeader, ConfirmDialog, ErrorState, Field, Input, LoadingRegion, Skeleton, useToast } from '../components/ui';

const loadAccount: ResourceLoader<AccountData> = signal =>
    api.get<AccountData>('/Account', { signal }).then(response => response.data);

export default function Account() {
    const { data, error, isLoading, isFetching, reload } = useResource(loadAccount, 'Failed to load your account.');

    // The result of the last save. It wins over the loaded data, so a GET that was still in flight
    // when the change was saved can't put the old name back on screen.
    const [saved, setSaved] = useState<AccountData | null>(null);
    const account = saved ?? data;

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
                    <SteamAccountCard account={account} />
                    <SessionsCard />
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
            <CardHeader title="Display name" description="The name your teammates see on rosters, matches and stats. It starts as your Steam name." />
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

function SteamAccountCard({ account }: { account: AccountData }) {
    const steam = account.steam;

    return (
        <Card>
            <CardHeader
                title="Steam account"
                description="You sign in with this Steam account, and your team sees its name and profile on the roster. Roster Sensei never sees your Steam password."
            />
            <div className="border-t border-line px-5 py-4">
                {steam.steamId ? (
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
                    <p className="text-sm text-fg-muted">No Steam account on this account. It was made before sign-in went Steam-only.</p>
                )}
            </div>
        </Card>
    );
}

// For a lost or shared device: ends the session on every device, this one included.
function SessionsCard() {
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
                This signs you out on every device, this one too. Other devices are signed out within 15 minutes. You can sign back in with Steam any time.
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
                This permanently deletes your account, your team memberships, your availability, your map ratings and your notifications.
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
