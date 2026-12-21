import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import axios from 'axios';
import { format } from 'date-fns';
import { Bell, CalendarClock, CalendarPlus, CalendarSync, CalendarX2, LogOut, MessageSquarePlus, Moon, Sun, Trophy, UserRound, UsersRound, X, type LucideIcon } from 'lucide-react';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { useTheme } from '../theme/theme-context';
import { cx } from '../lib/cx';
import { describeNotification, type NotificationKind, type NotificationView } from '../lib/notifications';
import { type AppNotification, type Team, roleLabel } from '../types';
import { LogoMark } from './brand/logo';
import FeedbackModal from './feedback-modal';
import { Alert, Button, EmptyState, Field, IconButton, Modal, Select } from './ui';

interface TopNavigationProps {
    teams: Team[];
    selectedTeam: Team | null;
    onSelectTeam: (teamId: number) => void;
    onLogout: () => void;
    /** Changes when the bell should load again, e.g. after the master tester sent test data. */
    refreshKey?: number;
}

type Feedback = { type: 'error'; text: string } | null;

/** A notification the bell knows how to show. */
type ShownNotification = AppNotification & { view: NotificationView };

const KIND_ICONS: Record<NotificationKind, LucideIcon> = {
    availability: CalendarClock,
    scheduled: CalendarPlus,
    moved: CalendarSync,
    cancelled: CalendarX2,
    result: Trophy,
    lineup: UsersRound,
};

export default function TopNavigation({ teams, selectedTeam, onSelectTeam, onLogout, refreshKey }: TopNavigationProps) {
    const location = useLocation();
    const navigate = useNavigate();
    const { theme, toggleTheme } = useTheme();

    const [notifications, setNotifications] = useState<AppNotification[]>([]);
    const [showModal, setShowModal] = useState(false);
    const [feedback, setFeedback] = useState<Feedback>(null);

    // Only the latest fetch may update state. A new fetch and unmounting abort the one in flight, so
    // quick page changes don't pile up requests.
    const fetchController = useRef<AbortController | null>(null);
    const bellRef = useRef<HTMLButtonElement>(null);
    const feedbackRef = useRef<HTMLButtonElement>(null);
    const [showFeedback, setShowFeedback] = useState(false);

    const fetchBell = useCallback(() => {
        fetchController.current?.abort();
        const controller = new AbortController();
        fetchController.current = controller;
        // The list keeps the last one that loaded if the request fails; the next refresh tries again.
        api.get<AppNotification[]>('/notifications', { signal: controller.signal }).then(
            response => {
                if (!controller.signal.aborted) setNotifications(response.data);
            },
            () => undefined,
        );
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
    const total = unread;

    const openModal = () => {
        setFeedback(null);
        setShowModal(true);
    };

    const closeModal = () => {
        setShowModal(false);
        setFeedback(null);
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
    const isEmpty = shown.length === 0;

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

            <FeedbackModal open={showFeedback} onClose={() => setShowFeedback(false)} returnFocusRef={feedbackRef} />

            <Modal open={showModal} onClose={closeModal} title="Notifications" returnFocusRef={bellRef}>
                <div className="flex flex-col gap-5">
                    {feedback && <Alert tone={feedback.type === 'error' ? 'danger' : 'success'}>{feedback.text}</Alert>}

                    {isEmpty && (
                        <EmptyState compact icon={<Bell />} title="You're all caught up" description="Schedule changes, results, lineups and availability reminders show up here." />
                    )}

                    {shown.length > 0 && (
                        <section aria-labelledby="bell-updates" className="flex flex-col gap-3">
                            <div className="flex min-h-9 items-center justify-between gap-3">
                                <h3 id="bell-updates" className="text-xs font-semibold tracking-wide text-fg-subtle uppercase">Updates</h3>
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
    const Icon = KIND_ICONS[notification.view.kind];
    return (
        <li className={cx('flex items-start gap-3 rounded-md border p-3', isUnread ? 'border-line-strong bg-raised' : 'border-line bg-sunken')}>
            <span aria-hidden="true" className="mt-0.5 flex size-8 shrink-0 items-center justify-center rounded-full bg-accent-soft text-accent-text">
                <Icon className="size-4" />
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
