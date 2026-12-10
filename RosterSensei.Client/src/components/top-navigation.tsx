import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import axios from 'axios';
import { format } from 'date-fns';
import { Bell, CalendarClock, LogOut, Mail, MessageSquarePlus, Moon, Sun, UserRound, X } from 'lucide-react';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { useTheme } from '../theme/theme-context';
import { cx } from '../lib/cx';
import { formatExpiresIn } from '../lib/format';
import { describeNotification, type NotificationView } from '../lib/notifications';
import { type AppNotification, type Team, type TeamInvite, roleLabel } from '../types';
import { LogoMark } from './brand/logo';
import FeedbackModal from './feedback-modal';
import { Alert, Button, EmptyState, Field, IconButton, Modal, Select } from './ui';

interface TopNavigationProps {
    teams: Team[];
    selectedTeam: Team | null;
    onSelectTeam: (teamId: number) => void;
    onInviteAccepted: () => void;
    onLogout: () => void;
    /** Changes when the bell should load again, e.g. after the master tester sent test data. */
    refreshKey?: number;
}

type Feedback = { type: 'success' | 'error'; text: string } | null;

/** A notification the bell knows how to show. */
type ShownNotification = AppNotification & { view: NotificationView };

export default function TopNavigation({ teams, selectedTeam, onSelectTeam, onInviteAccepted, onLogout, refreshKey }: TopNavigationProps) {
    const location = useLocation();
    const navigate = useNavigate();
    const { theme, toggleTheme } = useTheme();

    const [invites, setInvites] = useState<TeamInvite[]>([]);
    const [notifications, setNotifications] = useState<AppNotification[]>([]);
    const [showModal, setShowModal] = useState(false);
    const [respondingIds, setRespondingIds] = useState<number[]>([]);
    const [feedback, setFeedback] = useState<Feedback>(null);

    // Only the latest fetch may update state. A new fetch, a successful response and unmounting
    // all abort the one in flight, so an older response can't bring back an invite that was just
    // answered and quick page changes don't pile up requests.
    const fetchController = useRef<AbortController | null>(null);
    const respondingRef = useRef(new Set<number>());
    const bellRef = useRef<HTMLButtonElement>(null);
    const feedbackRef = useRef<HTMLButtonElement>(null);
    const [showFeedback, setShowFeedback] = useState(false);

    const fetchBell = useCallback(async () => {
        fetchController.current?.abort();
        const controller = new AbortController();
        fetchController.current = controller;
        // Each list keeps the last one that loaded if its request fails; the next refresh tries again.
        const [invitesResult, notificationsResult] = await Promise.allSettled([
            api.get<TeamInvite[]>('/Teams/my-invites', { signal: controller.signal }),
            api.get<AppNotification[]>('/notifications', { signal: controller.signal }),
        ]);
        if (controller.signal.aborted) return;
        if (invitesResult.status === 'fulfilled') setInvites(invitesResult.value.data);
        if (notificationsResult.status === 'fulfilled') setNotifications(notificationsResult.value.data);
    }, []);

    useEffect(() => {
        fetchBell();
    }, [location.pathname, refreshKey, fetchBell]);

    useEffect(() => () => fetchController.current?.abort(), []);

    const shown: ShownNotification[] = notifications.flatMap(n => {
        const view = describeNotification(n);
        return view ? [{ ...n, view }] : [];
    });
    const unread = shown.filter(n => !n.readAt).length;
    const total = invites.length + unread;

    const openModal = () => {
        setFeedback(null);
        setShowModal(true);
    };

    const closeModal = () => {
        setShowModal(false);
        setFeedback(null);
    };

    const handleInviteResponse = async (invite: TeamInvite, isAccepted: boolean) => {
        if (respondingRef.current.has(invite.inviteId)) return;
        respondingRef.current.add(invite.inviteId);
        setRespondingIds(ids => [...ids, invite.inviteId]);
        setFeedback(null);

        try {
            // The endpoint takes a bare JSON boolean: POST /api/Teams/invites/{id}/respond with body `true` or `false`.
            const response = await api.post<{ message?: string }>(`/Teams/invites/${invite.inviteId}/respond`, isAccepted);

            fetchController.current?.abort();
            setInvites(prev => prev.filter(inv => inv.inviteId !== invite.inviteId));
            setFeedback({
                type: 'success',
                text: response.data?.message ?? (isAccepted ? `You joined ${invite.teamName}.` : 'Invite declined.'),
            });

            if (isAccepted) onInviteAccepted();
        } catch (err) {
            setFeedback({ type: 'error', text: getApiErrorMessage(err, 'Failed to process your response. Please try again.') });

            // A 400, 403 or 404 means the invite is no longer answerable (already answered, already a
            // member, deleted...), so reload the list instead of leaving a stale invite on screen.
            const status = axios.isAxiosError(err) ? err.response?.status : undefined;
            if (status === 400 || status === 403 || status === 404) fetchBell();
        } finally {
            respondingRef.current.delete(invite.inviteId);
            setRespondingIds(ids => ids.filter(id => id !== invite.inviteId));
        }
    };

    // Reading is shown at once; a failed request only means it shows as unread again on the next load.
    const markRead = (ids: number[]) => {
        const now = new Date().toISOString();
        setNotifications(list => list.map(n => (ids.includes(n.id) && !n.readAt ? { ...n, readAt: now } : n)));
    };

    const openNotification = (notification: ShownNotification) => {
        if (!notification.readAt) {
            markRead([notification.id]);
            api.post(`/notifications/${notification.id}/read`).catch(() => undefined);
        }
        if (notification.teamId != null && notification.teamId !== selectedTeam?.id && teams.some(t => t.id === notification.teamId)) {
            onSelectTeam(notification.teamId);
        }
        closeModal();
        navigate(notification.view.to);
    };

    const markAllRead = () => {
        setFeedback(null);
        markRead(shown.map(n => n.id));
        api.post('/notifications/read-all').catch(() => undefined);
    };

    const dismiss = async (notification: ShownNotification) => {
        setFeedback(null);
        setNotifications(list => list.filter(n => n.id !== notification.id));
        try {
            await api.delete(`/notifications/${notification.id}`);
        } catch (err) {
            const status = axios.isAxiosError(err) ? err.response?.status : undefined;
            // Already gone is what was asked for.
            if (status !== 404) setFeedback({ type: 'error', text: getApiErrorMessage(err, "Couldn't dismiss the notification.") });
            fetchBell();
        }
    };

    const nextTheme = theme === 'dark' ? 'light' : 'dark';
    const isEmpty = invites.length === 0 && shown.length === 0;

    return (
        <>
            <header className="flex h-16 shrink-0 items-center gap-2 border-b border-line bg-surface px-3 lg:px-6">
                <LogoMark size={28} className="shrink-0 lg:hidden" />

                <div className="min-w-0 flex-1 lg:max-w-xs">
                    {teams.length > 0 && selectedTeam && (
                        <Field label="Team" hideLabel>
                            <Select
                                value={selectedTeam.id}
                                onChange={onSelectTeam}
                                options={teams.map(team => ({ value: team.id, label: team.name, hint: roleLabel(team) }))}
                            />
                        </Field>
                    )}
                </div>

                <div className="ml-auto flex shrink-0 items-center gap-1">
                    <IconButton
                        ref={bellRef}
                        onClick={openModal}
                        label={total > 0 ? `Notifications, ${total} new` : 'Notifications'}
                        icon={<Bell className="size-5" aria-hidden="true" />}
                        badge={total}
                    />
                    {/* Phones have no room for it next to the team picker; the Account page has it there. */}
                    <IconButton
                        ref={feedbackRef}
                        onClick={() => setShowFeedback(true)}
                        label="Send feedback"
                        className="max-lg:hidden"
                        icon={<MessageSquarePlus className="size-5" aria-hidden="true" />}
                    />
                    <IconButton
                        onClick={toggleTheme}
                        label={`Switch to ${nextTheme} theme`}
                        icon={theme === 'dark' ? <Sun className="size-5" aria-hidden="true" /> : <Moon className="size-5" aria-hidden="true" />}
                    />
                    {/* The sidebar has this link on large screens. */}
                    <Link
                        to="/account"
                        aria-label="Account"
                        title="Account"
                        className="inline-flex size-11 shrink-0 items-center justify-center rounded-md text-fg-muted transition-colors duration-150 hover:bg-hover hover:text-fg lg:hidden"
                    >
                        <UserRound className="size-5" aria-hidden="true" />
                    </Link>
                    <IconButton onClick={onLogout} label="Log out" className="lg:hidden" icon={<LogOut className="size-5" aria-hidden="true" />} />
                </div>
            </header>

            {invites.length > 0 && (
                <section aria-label="Pending invites" className="flex shrink-0 flex-wrap items-center justify-between gap-x-4 gap-y-2 border-b border-line bg-accent-soft px-4 py-2 lg:px-6">
                    <p className="flex items-center gap-2 text-sm text-fg">
                        <Mail className="size-4 shrink-0 text-accent-text" aria-hidden="true" />
                        <span>You have <strong>{invites.length}</strong> pending team invite{invites.length > 1 ? 's' : ''}.</span>
                    </p>
                    <Button size="sm" onClick={openModal}>View invites</Button>
                </section>
            )}

            <FeedbackModal open={showFeedback} onClose={() => setShowFeedback(false)} returnFocusRef={feedbackRef} />

            <Modal open={showModal} onClose={closeModal} title="Notifications" returnFocusRef={bellRef}>
                <div className="flex flex-col gap-5">
                    {feedback && <Alert tone={feedback.type === 'error' ? 'danger' : 'success'}>{feedback.text}</Alert>}

                    {isEmpty && (
                        <EmptyState compact icon={<Bell />} title="You're all caught up" description="Team invites and availability reminders show up here." />
                    )}

                    {invites.length > 0 && (
                        <section aria-labelledby="bell-invites" className="flex flex-col gap-3">
                            <h3 id="bell-invites" className="text-xs font-semibold tracking-wide text-fg-subtle uppercase">Team invites</h3>
                            <ul className="flex flex-col gap-3">
                                {invites.map(invite => {
                                    const isResponding = respondingIds.includes(invite.inviteId);
                                    return (
                                        <li key={invite.inviteId} className="flex flex-col justify-between gap-3 rounded-md border border-line bg-sunken p-4 sm:flex-row sm:items-center">
                                            <div className="min-w-0">
                                                <h4 className="font-bold break-words text-fg">{invite.teamName}</h4>
                                                <p className="text-sm text-fg-muted">Invited by <span className="font-medium text-fg">{invite.senderUsername}</span></p>
                                                <p className="text-xs text-fg-subtle">{formatExpiresIn(invite.expiresAt)}</p>
                                            </div>
                                            <div className="flex shrink-0 gap-2">
                                                <Button size="sm" onClick={() => handleInviteResponse(invite, true)} loading={isResponding} aria-label={`Accept invite to ${invite.teamName}`}>
                                                    Accept
                                                </Button>
                                                <Button size="sm" variant="secondary" onClick={() => handleInviteResponse(invite, false)} disabled={isResponding} aria-label={`Decline invite to ${invite.teamName}`}>
                                                    Decline
                                                </Button>
                                            </div>
                                        </li>
                                    );
                                })}
                            </ul>
                        </section>
                    )}

                    {shown.length > 0 && (
                        <section aria-labelledby="bell-reminders" className="flex flex-col gap-3">
                            <div className="flex min-h-9 items-center justify-between gap-3">
                                <h3 id="bell-reminders" className="text-xs font-semibold tracking-wide text-fg-subtle uppercase">Reminders</h3>
                                {unread > 0 && <Button size="sm" variant="ghost" onClick={markAllRead}>Mark all as read</Button>}
                            </div>
                            <ul className="flex flex-col gap-2">
                                {shown.map(notification => (
                                    <NotificationItem
                                        key={notification.id}
                                        notification={notification}
                                        onOpen={() => openNotification(notification)}
                                        onDismiss={() => dismiss(notification)}
                                    />
                                ))}
                            </ul>
                        </section>
                    )}
                </div>
            </Modal>
        </>
    );
}

function NotificationItem({ notification, onOpen, onDismiss }: { notification: ShownNotification; onOpen: () => void; onDismiss: () => void }) {
    const messageId = useId();
    const isUnread = !notification.readAt;
    return (
        <li className={cx('flex items-start gap-3 rounded-md border p-3', isUnread ? 'border-line-strong bg-raised' : 'border-line bg-sunken')}>
            <span aria-hidden="true" className="mt-0.5 flex size-8 shrink-0 items-center justify-center rounded-full bg-accent-soft text-accent-text">
                <CalendarClock className="size-4" />
            </span>
            <button
                type="button"
                onClick={onOpen}
                className="min-w-0 flex-1 rounded text-left focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-(--rs-focus)"
            >
                <span id={messageId} className={cx('block text-sm break-words', isUnread ? 'font-semibold text-fg' : 'text-fg-muted')}>
                    {notification.view.message}
                </span>
                <span className="mt-1 flex flex-wrap items-center gap-x-2 text-xs text-fg-subtle">
                    {notification.teamName && <span className="font-medium">{notification.teamName}</span>}
                    <time dateTime={notification.createdAt} className="tabular-nums">{format(new Date(notification.createdAt), 'd MMM, HH:mm')}</time>
                    {isUnread && <span className="sr-only">Unread</span>}
                </span>
            </button>
            {isUnread && <span aria-hidden="true" className="mt-2 size-2 shrink-0 rounded-full bg-accent" />}
            <IconButton size="sm" label="Dismiss" aria-describedby={messageId} icon={<X className="size-4" aria-hidden="true" />} onClick={onDismiss} />
        </li>
    );
}
