import { useCallback, useEffect, useRef, useState } from 'react';
import { ArrowRightLeft, Check, Copy, EllipsisVertical, Gamepad2, Link2, Link2Off, LogOut, Shield, ShieldAlert, Trash2, UserMinus, UserPlus, Users } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useResource, type Resource, type ResourceLoader } from '../hooks/use-resource';
import { TEAM_ROLES, type CreatedInvite, type Team, type TeamMember, type TeamPendingInvite, type TeamRole, canManageTeam, canReceiveOwnership, inviteLink } from '../types';
import { formatExpiresIn } from '../lib/format';
import { OwnerBadge, RoleBadge } from '../components/domain-badges';
import { useLayoutContext } from '../components/layout-context';
import PageHeader, { PageContainer } from '../components/page-header';
import TeamGate from '../components/team-gate';
import {
    Alert,
    Avatar,
    Button,
    Card,
    CardHeader,
    ConfirmDialog,
    EmptyState,
    ErrorState,
    Field,
    IconButton,
    Input,
    LoadingRegion,
    Menu,
    MenuItem,
    MenuSeparator,
    Modal,
    Select,
    Skeleton,
    useToast,
} from '../components/ui';

/**
 * The dialog on screen. Only one can be open at a time, and each kind carries exactly what it
 * needs, so there is no "kick dialog without a member" to guard against.
 */
type Dialog =
    | { kind: 'none' }
    | { kind: 'invite' }
    | { kind: 'role'; member: TeamMember; newRole: TeamRole }
    | { kind: 'transfer'; member: TeamMember }
    | { kind: 'kick'; member: TeamMember }
    | { kind: 'leave' }
    | { kind: 'delete' };

const NO_DIALOG: Dialog = { kind: 'none' };

export default function TeamRoster() {
    return (
        <TeamGate title="Team roster">
            {team => <RosterContent key={team.id} team={team} />}
        </TeamGate>
    );
}

function RosterContent({ team }: { team: Team }) {
    const { reloadTeams } = useLayoutContext();
    const toast = useToast();

    const load = useCallback<ResourceLoader<TeamMember[]>>(
        signal => api.get<TeamMember[]>(`/Teams/${team.id}/members`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: members, error, isLoading, isFetching, reload } = useResource(load, 'Failed to load team members.');

    // Only managers may list invites; for everyone else the request is skipped.
    const canInvite = canManageTeam(team);
    const loadInvites = useCallback<ResourceLoader<TeamPendingInvite[]>>(
        signal => canInvite
            ? api.get<TeamPendingInvite[]>(`/Teams/${team.id}/invites`, { signal }).then(response => response.data)
            : Promise.resolve([]),
        [team.id, canInvite],
    );
    const invites = useResource(loadInvites, 'Failed to load pending invites.');

    const [dialog, setDialog] = useState<Dialog>(NO_DIALOG);
    // The request of whichever confirmation or role dialog is open. The invite dialog keeps its own.
    const action = useAction();

    const isOwner = team.isOwner;

    // Focus returns to a removed player's menu button when the dialog closes, and the button then
    // disappears with their row once the list refreshes. Keep keyboard users in the page.
    const awaitingRemoval = useRef(false);
    useEffect(() => {
        if (!awaitingRemoval.current) return;
        awaitingRemoval.current = false;
        if (document.activeElement === document.body) document.getElementById('main')?.focus({ preventScroll: true });
    }, [members]);

    // Opening a dialog forgets the failure of the one before it.
    const openDialog = (next: Dialog) => {
        action.reset();
        setDialog(next);
    };

    const closeDialog = () => setDialog(NO_DIALOG);

    // A change to one member: on success the list refreshes and the dialog closes.
    const runAction = async (request: () => Promise<unknown>, successMessage: string, failureMessage: string, onDone?: () => void) => {
        const result = await action.run(request, failureMessage);
        if (!result.ok) return;
        toast.success(successMessage);
        reload();
        onDone?.();
        closeDialog();
    };

    const executeKick = (member: TeamMember) => runAction(
        () => api.delete(`/Teams/${team.id}/members/${member.id}`),
        `Removed ${member.username} from the team.`,
        'Failed to remove member.',
        () => { awaitingRemoval.current = true; },
    );

    const executeRoleChange = (member: TeamMember, newRole: TeamRole) => runAction(
        () => api.put(`/Teams/${team.id}/members/${member.id}/role`, { newRole }),
        `${member.username} is now ${newRole === 'Officer' ? 'an' : 'a'} ${newRole}.`,
        'Failed to change role.',
        member.isOwner ? reloadTeams : undefined, // The Owner changed their own role.
    );

    // Leaving or deleting removes the team from the list; the layout then falls back to another team or the empty state.
    const runTeamAction = async (request: () => Promise<{ data: { message: string } }>, failureMessage: string) => {
        const result = await action.run(request, failureMessage);
        if (!result.ok) return;
        toast.success(result.data.data.message);
        closeDialog();
        reloadTeams();
    };

    const executeLeaveTeam = () => runTeamAction(
        () => api.post<{ message: string }>(`/Teams/${team.id}/leave`),
        'Failed to leave the team.',
    );

    const executeDeleteTeam = () => runTeamAction(
        () => api.delete<{ message: string }>(`/Teams/${team.id}`),
        'Failed to delete the team.',
    );

    const executeTransfer = (member: TeamMember) => runAction(
        () => api.put(`/Teams/${team.id}/transfer-ownership`, { newOwnerId: member.id }),
        `Ownership transferred to ${member.username}.`,
        'Failed to transfer ownership.',
        reloadTeams, // The current user's own role just changed.
    );

    return (
        <PageContainer>
            <PageHeader
                title="Team roster"
                description="Manage your players and roles."
                actions={canInvite && (
                    <Button onClick={() => openDialog({ kind: 'invite' })} leftIcon={<UserPlus className="size-4" aria-hidden="true" />}>Invite player</Button>
                )}
            />

            {error && members && <Alert tone="danger" className="mb-4">{error}</Alert>}

            <Card className="overflow-hidden">
                {isLoading ? (
                    <RosterSkeleton />
                ) : error && !members ? (
                    <ErrorState title="Couldn't load the roster" message={error} onRetry={reload} retrying={isFetching} />
                ) : !members || members.length === 0 ? (
                    <EmptyState
                        icon={<Users />}
                        title="No members found"
                        description="Invited players appear here once they accept."
                    />
                ) : (
                    <table className="w-full table-fixed text-left text-sm">
                        <caption className="sr-only">Members of {team.name}</caption>
                        <thead className="border-b border-line text-xs font-semibold tracking-wide text-fg-subtle uppercase">
                            <tr>
                                <th scope="col" className="px-4 py-3 lg:px-5">Player</th>
                                <th scope="col" className="w-28 px-2 py-3 sm:w-36">Role</th>
                                <th scope="col" className="hidden w-36 px-2 py-3 md:table-cell">Joined</th>
                                <th scope="col" className="w-14 py-3 pr-3"><span className="sr-only">Actions</span></th>
                            </tr>
                        </thead>
                        <tbody className="divide-y divide-line">
                            {members.map(member => (
                                <tr key={member.id} className="transition-colors hover:bg-hover">
                                    <td className="px-4 py-3 lg:px-5">
                                        <div className="flex min-w-0 items-center gap-3">
                                            <Avatar name={member.username} imageUrl={member.steamAvatarUrl} className="max-sm:hidden" />
                                            <div className="min-w-0">
                                                <p className="flex min-w-0 items-center gap-1.5">
                                                    <span className="truncate font-semibold text-fg">{member.username}</span>
                                                    {member.steamProfileUrl && (
                                                        <a
                                                            href={member.steamProfileUrl}
                                                            target="_blank"
                                                            rel="noopener noreferrer"
                                                            title={member.steamVerified
                                                                ? `${member.username}'s Steam profile`
                                                                : `${member.username}'s Steam profile (unverified: added by pasting an ID, not by signing in through Steam)`}
                                                            className="inline-flex min-w-0 shrink items-center gap-1 rounded px-1 text-xs font-semibold text-fg-subtle hover:bg-hover hover:text-fg"
                                                        >
                                                            {member.steamVerified
                                                                ? <Gamepad2 className="size-3.5 shrink-0" aria-hidden="true" />
                                                                : <ShieldAlert className="size-3.5 shrink-0 text-warning" aria-hidden="true" />}
                                                            <span className="truncate">{member.steamPersonaName || 'Steam'}</span>
                                                            <span className="sr-only">
                                                                {member.steamPersonaName ? ' on Steam, ' : ' '}profile of {member.username}{member.steamVerified ? '' : ', unverified'} (opens in a new tab)
                                                            </span>
                                                        </a>
                                                    )}
                                                </p>
                                            </div>
                                        </div>
                                    </td>
                                    <td className="px-2 py-3">
                                        <div className="flex flex-wrap gap-1">
                                            {member.isOwner && <OwnerBadge />}
                                            <RoleBadge role={member.role} />
                                        </div>
                                    </td>
                                    <td className="hidden px-2 py-3 text-fg-muted tabular-nums md:table-cell">
                                        {new Date(member.joinedAt).toLocaleDateString()}
                                    </td>
                                    <td className="py-3 pr-3 text-right">
                                        {isOwner && (
                                            <Menu
                                                label={`Actions for ${member.username}`}
                                                renderTrigger={trigger => (
                                                    <IconButton {...trigger} size="sm" label={`Actions for ${member.username}`} icon={<EllipsisVertical className="size-5" aria-hidden="true" />} />
                                                )}
                                            >
                                                <MenuItem icon={<Shield />} onSelect={() => openDialog({ kind: 'role', member, newRole: member.role })}>Change role</MenuItem>
                                                {/* The Owner can change their own role, but can't transfer to or kick themselves. */}
                                                {!member.isOwner && (<>
                                                <MenuItem
                                                    icon={<ArrowRightLeft />}
                                                    disabled={!canReceiveOwnership(member)}
                                                    hint={canReceiveOwnership(member) ? undefined : 'Make them an Officer or a Coach first'}
                                                    onSelect={() => openDialog({ kind: 'transfer', member })}
                                                >
                                                    Transfer ownership
                                                </MenuItem>
                                                <MenuSeparator />
                                                <MenuItem icon={<UserMinus />} tone="danger" onSelect={() => openDialog({ kind: 'kick', member })}>Kick player</MenuItem>
                                                </>)}
                                            </Menu>
                                        )}
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                )}
            </Card>

            {canInvite && <PendingInvites teamId={team.id} resource={invites} />}

            <Card className="mt-6">
                <CardHeader title="Team settings" />
                <div className="divide-y divide-line border-t border-line">
                    <div className="flex flex-col gap-3 px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
                        <div className="min-w-0">
                            <p className="font-semibold text-fg">Leave team</p>
                            <p className="text-sm break-words text-fg-subtle">
                                {isOwner
                                    ? 'You own this team. Transfer ownership to an Officer or a Coach or delete the team before leaving.'
                                    : `You lose access to ${team.name}. You can only rejoin with a new invite.`}
                            </p>
                        </div>
                        <Button
                            variant="secondary"
                            className="shrink-0"
                            onClick={() => openDialog({ kind: 'leave' })}
                            disabled={isOwner}
                            title={isOwner ? 'Transfer ownership or delete the team first' : undefined}
                            leftIcon={<LogOut className="size-4" aria-hidden="true" />}
                        >
                            Leave team
                        </Button>
                    </div>
                    {isOwner && (
                        <div className="flex flex-col gap-3 px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
                            <div className="min-w-0">
                                <p className="font-semibold text-fg">Delete team</p>
                                <p className="text-sm text-fg-subtle">Permanently deletes the team with its roster, invites, matches and calendar events.</p>
                            </div>
                            <Button
                                variant="danger"
                                className="shrink-0"
                                onClick={() => openDialog({ kind: 'delete' })}
                                leftIcon={<Trash2 className="size-4" aria-hidden="true" />}
                            >
                                Delete team
                            </Button>
                        </div>
                    )}
                </div>
            </Card>

            {/* Each dialog is mounted only while it is the open one, so it always starts clean. */}
            {dialog.kind === 'invite' && (
                <InviteDialog
                    teamId={team.id}
                    onClose={closeDialog}
                    onCreated={invites.reload}
                />
            )}

            {dialog.kind === 'kick' && (
                <ConfirmDialog
                    open
                    onClose={closeDialog}
                    onConfirm={() => executeKick(dialog.member)}
                    title="Kick player"
                    confirmLabel="Kick player"
                    busyLabel="Removing..."
                    busy={action.isRunning}
                    error={action.error}
                >
                    Remove <strong className="text-fg">{dialog.member.username}</strong> from the team? They will lose access to team data.
                </ConfirmDialog>
            )}

            {dialog.kind === 'transfer' && (
                <ConfirmDialog
                    open
                    onClose={closeDialog}
                    onConfirm={() => executeTransfer(dialog.member)}
                    title="Transfer ownership"
                    confirmLabel="Transfer"
                    busyLabel="Transferring..."
                    busy={action.isRunning}
                    error={action.error}
                    confirmationText="CONFIRM"
                >
                    You are about to transfer full team ownership to <strong className="text-fg">{dialog.member.username}</strong>. You keep your role ({team.currentUserRole}) but lose Owner privileges, including managing roles and the roster.
                </ConfirmDialog>
            )}

            {dialog.kind === 'leave' && (
                <ConfirmDialog
                    open
                    onClose={closeDialog}
                    onConfirm={executeLeaveTeam}
                    title="Leave team"
                    confirmLabel="Leave team"
                    busyLabel="Leaving..."
                    busy={action.isRunning}
                    error={action.error}
                >
                    Are you sure you want to leave <strong className="text-fg">{team.name}</strong>? You will need a new invite to rejoin.
                </ConfirmDialog>
            )}

            {dialog.kind === 'delete' && (
                <ConfirmDialog
                    open
                    onClose={closeDialog}
                    onConfirm={executeDeleteTeam}
                    title="Delete team"
                    confirmLabel="Delete team"
                    busyLabel="Deleting..."
                    busy={action.isRunning}
                    error={action.error}
                    confirmationText={team.name}
                >
                    This permanently deletes <strong className="text-fg">{team.name}</strong> with its roster, pending invites, matches and calendar events. This cannot be undone.
                </ConfirmDialog>
            )}

            {dialog.kind === 'role' && (
                <Modal
                    open
                    onClose={closeDialog}
                    title={`Change role: ${dialog.member.username}`}
                    size="sm"
                    busy={action.isRunning}
                    footer={
                        <>
                            <Button variant="ghost" onClick={closeDialog} disabled={action.isRunning}>Cancel</Button>
                            <Button onClick={() => executeRoleChange(dialog.member, dialog.newRole)} loading={action.isRunning} loadingText="Saving...">Save role</Button>
                        </>
                    }
                >
                    <div className="flex flex-col gap-4">
                        {action.error && <Alert tone="danger">{action.error}</Alert>}
                        <Field label="Role" hint="A team has one Captain and any number of Officers and Coaches, who have the same rights as the Captain. Coaches don't play, so they can't be put in a lineup. The Owner keeps Owner rights whatever their role. Ownership can only be transferred to an Officer or a Coach.">
                            <Select
                                value={dialog.newRole}
                                onChange={newRole => setDialog({ ...dialog, newRole })}
                                options={TEAM_ROLES.map(role => ({ value: role, label: role }))}
                                data-autofocus
                            />
                        </Field>
                    </div>
                </Modal>
            )}
        </PageContainer>
    );
}

function RosterSkeleton() {
    return (
        <LoadingRegion label="Loading players" className="divide-y divide-line">
            {Array.from({ length: 5 }, (_, index) => (
                <div key={index} className="flex items-center gap-3 p-4">
                    <Skeleton className="size-10 shrink-0 rounded-full" />
                    <div className="flex-1 space-y-2">
                        <Skeleton className="h-4 w-1/3" />
                        <Skeleton className="h-3 w-1/2" />
                    </div>
                    <Skeleton className="h-6 w-16 shrink-0" />
                </div>
            ))}
        </LoadingRegion>
    );
}

interface PendingInvitesProps {
    teamId: number;
    resource: Resource<TeamPendingInvite[]>;
}

// The team's open invites. Each one can be canceled until it is answered or expires.
function PendingInvites({ teamId, resource }: PendingInvitesProps) {
    const { data, error, isLoading, reload } = resource;
    const toast = useToast();
    const cancel = useAction();
    const [cancelingId, setCancelingId] = useState<number | null>(null);

    const cancelInvite = async (invite: TeamPendingInvite) => {
        if (cancel.isRunning) return;
        setCancelingId(invite.inviteId);
        const result = await cancel.run(() => api.delete(`/Teams/${teamId}/invites/${invite.inviteId}`), 'Failed to cancel the invite.');
        setCancelingId(null);
        // Refresh either way: a failure usually means it was just answered, and the list may now be empty.
        reload();
        if (result.ok) toast.success('Invite link canceled.');
        else if (!result.ignored) toast.error(result.message);
    };

    if (isLoading || (!error && (!data || data.length === 0))) return null;

    return (
        <Card className="mt-6 overflow-hidden">
            <CardHeader title="Unused invite links" description="Each link lets one person join. A link can't be shown again; make a new one if it got lost." />
            {error && !data && <div className="px-5 pb-4"><Alert tone="danger">{error}</Alert></div>}
            {data && data.length > 0 && (
                <ul className="divide-y divide-line border-t border-line">
                    {data.map(invite => (
                        <li key={invite.inviteId} className="flex flex-col gap-3 px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
                            <div className="min-w-0">
                                <p className="truncate font-semibold text-fg">Link by {invite.senderUsername}</p>
                                <p className="text-xs text-fg-subtle">
                                    Made <time dateTime={invite.createdAt}>{new Date(invite.createdAt).toLocaleString()}</time> · <time dateTime={invite.expiresAt} title={new Date(invite.expiresAt).toLocaleString()}>{formatExpiresIn(invite.expiresAt)}</time>
                                </p>
                            </div>
                            <Button
                                variant="secondary"
                                size="sm"
                                className="shrink-0"
                                onClick={() => cancelInvite(invite)}
                                loading={cancelingId === invite.inviteId}
                                loadingText="Canceling..."
                                disabled={cancel.isRunning && cancelingId !== invite.inviteId}
                                aria-label={`Cancel the link ${invite.senderUsername} made ${new Date(invite.createdAt).toLocaleString()}`}
                                leftIcon={<Link2Off className="size-4" aria-hidden="true" />}
                            >
                                Cancel link
                            </Button>
                        </li>
                    ))}
                </ul>
            )}
        </Card>
    );
}

interface InviteDialogProps {
    teamId: number;
    onClose: () => void;
    onCreated: () => void;
}

// Mounted only while open, so a link made last time is gone the next time it opens: each link works for
// one player, so sending the same one twice would only leave the second player stuck.
function InviteDialog({ teamId, onClose, onCreated }: InviteDialogProps) {
    const toast = useToast();
    const create = useAction();
    const [link, setLink] = useState<CreatedInvite | null>(null);
    const [copied, setCopied] = useState(false);
    const linkInput = useRef<HTMLInputElement>(null);

    const createLink = async () => {
        const result = await create.run(() => api.post<CreatedInvite>(`/Teams/${teamId}/invites`), 'Failed to make an invite link.');
        if (!result.ok) return;
        setLink(result.data.data);
        setCopied(false);
        onCreated();
    };

    const copyLink = async () => {
        if (!link) return;
        try {
            await navigator.clipboard.writeText(inviteLink(link.token));
            setCopied(true);
            toast.success('Invite link copied.');
        } catch {
            // No clipboard access (an old browser, or permission denied): select it for a manual copy.
            linkInput.current?.select();
            toast.error("Couldn't copy automatically. The link is selected, so copy it by hand.");
        }
    };

    return (
        <Modal
            open
            onClose={onClose}
            title="Invite a player"
            size="sm"
            busy={create.isRunning}
            footer={
                link ? (
                    <>
                        <Button variant="ghost" onClick={createLink} loading={create.isRunning} loadingText="Making..." leftIcon={<Link2 className="size-4" aria-hidden="true" />}>
                            Make another link
                        </Button>
                        <Button onClick={onClose}>Done</Button>
                    </>
                ) : (
                    <>
                        <Button variant="ghost" onClick={onClose} disabled={create.isRunning}>Cancel</Button>
                        <Button onClick={createLink} loading={create.isRunning} loadingText="Making..." leftIcon={<Link2 className="size-4" aria-hidden="true" />} data-autofocus>
                            Make invite link
                        </Button>
                    </>
                )
            }
        >
            <div className="flex flex-col gap-4">
                {create.error && <Alert tone="danger">{create.error}</Alert>}
                {!link ? (
                    <p className="text-sm text-fg-muted">
                        Make a link and send it to the player any way you like, on Discord or in a Steam chat. They sign in with Steam or a password and join as a Player. Each link works for one player and expires after 3 days.
                    </p>
                ) : (
                    <>
                        <Field label="Invite link" hint={`Works for one player. ${formatExpiresIn(link.expiresAt)}. Copy it now: it can't be shown again.`}>
                            <Input ref={linkInput} value={inviteLink(link.token)} readOnly onFocus={e => e.currentTarget.select()} data-autofocus />
                        </Field>
                        <div>
                            <Button
                                variant="secondary"
                                onClick={copyLink}
                                leftIcon={copied ? <Check className="size-4" aria-hidden="true" /> : <Copy className="size-4" aria-hidden="true" />}
                            >
                                {copied ? 'Copied' : 'Copy link'}
                            </Button>
                        </div>
                    </>
                )}
            </div>
        </Modal>
    );
}
