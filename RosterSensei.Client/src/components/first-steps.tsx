import { useState, type ReactNode } from 'react';
import { CalendarDays, Circle, CircleCheck, Gamepad2, Swords, UserPlus, X } from 'lucide-react';
import api from '../services/api';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { type Account, type Team, type TeamDashboardData } from '../types';
import { cx } from '../lib/cx';
import InviteDialog from './invite-dialog';
import { Button, Card, CardHeader, IconButton, LinkButton } from './ui';

// Hidden per team and per browser: dismissing it is a matter of taste, not something worth syncing.
const hiddenKey = (teamId: number) => `rs-first-steps-hidden-${teamId}`;

function readHidden(teamId: number) {
    try {
        return localStorage.getItem(hiddenKey(teamId)) === '1';
    } catch {
        return false;
    }
}

function saveHidden(teamId: number) {
    try {
        localStorage.setItem(hiddenKey(teamId), '1');
    } catch {
        // Storage is blocked: the card still hides until the page is reloaded.
    }
}

const loadAccount: ResourceLoader<Account> = signal =>
    api.get<Account>('/Account', { signal }).then(response => response.data);

interface FirstStepsProps {
    team: Team;
    dashboard: TeamDashboardData;
    onAddMatch: () => void;
}

/**
 * What a manager of a new team does next: get players in, link Steam and put something on the
 * schedule. Each step ticks itself off from the team's data, and the card goes away once all of
 * them are done or the manager hides it.
 */
export default function FirstSteps(props: FirstStepsProps) {
    const [hidden, setHidden] = useState(() => readHidden(props.team.id));
    if (hidden) return null;

    const hide = () => {
        saveHidden(props.team.id);
        setHidden(true);
    };

    return <FirstStepsCard {...props} onHide={hide} />;
}

function FirstStepsCard({ team, dashboard, onAddMatch, onHide }: FirstStepsProps & { onHide: () => void }) {
    // Only loaded while the card can show. If it fails, the Steam step simply stays open.
    const account = useResource(loadAccount, 'Failed to load your account.');
    const [isInviteOpen, setIsInviteOpen] = useState(false);

    // Wait for the account, so the card doesn't appear and then vanish when everything turns out done.
    if (account.isLoading) return null;

    const steps = {
        invite: dashboard.totalMembers > 1,
        steam: !!account.data?.steam.steamId,
        schedule: dashboard.hasMatchesOrEvents,
    };
    const doneCount = Object.values(steps).filter(Boolean).length;
    const total = Object.keys(steps).length;
    if (doneCount === total) return null;

    return (
        <Card aria-labelledby="first-steps-title">
            <CardHeader
                title={<span id="first-steps-title">First steps</span>}
                description={<>Get <span className="font-semibold text-fg-muted">{team.name}</span> ready to play. {doneCount} of {total} done.</>}
                action={<IconButton size="sm" label="Hide first steps" icon={<X className="size-5" aria-hidden="true" />} onClick={onHide} className="-mt-2 -mr-2" />}
            />
            <ol className="divide-y divide-line border-t border-line">
                <Step
                    done={steps.invite}
                    title="Invite your players"
                    description="Make an invite link and send it on Discord or in a Steam chat. This is ticked off once someone joins."
                    actions={
                        <Button size="sm" onClick={() => setIsInviteOpen(true)} leftIcon={<UserPlus className="size-4" aria-hidden="true" />}>
                            Invite players
                        </Button>
                    }
                />
                <Step
                    done={steps.steam}
                    title="Link your Steam account"
                    description="Demo imports then find you among the players automatically. Ask your players to link theirs too."
                    actions={
                        <LinkButton to="/account" size="sm" leftIcon={<Gamepad2 className="size-4" aria-hidden="true" />}>
                            Link Steam
                        </LinkButton>
                    }
                />
                <Step
                    done={steps.schedule}
                    title="Add your first match or event"
                    description="Enter a result or schedule a match, or put a practice on the calendar."
                    actions={
                        <>
                            <Button size="sm" variant="secondary" onClick={onAddMatch} leftIcon={<Swords className="size-4" aria-hidden="true" />}>
                                Add a match
                            </Button>
                            <LinkButton to="/calendar" size="sm" variant="ghost" leftIcon={<CalendarDays className="size-4" aria-hidden="true" />}>
                                Open calendar
                            </LinkButton>
                        </>
                    }
                />
            </ol>

            {isInviteOpen && <InviteDialog teamId={team.id} onClose={() => setIsInviteOpen(false)} />}
        </Card>
    );
}

interface StepProps {
    done: boolean;
    title: string;
    description: string;
    actions: ReactNode;
}

function Step({ done, title, description, actions }: StepProps) {
    return (
        <li className="flex flex-col gap-3 px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
            <div className="flex min-w-0 items-start gap-3">
                {done
                    ? <CircleCheck className="mt-0.5 size-5 shrink-0 text-success" aria-hidden="true" />
                    : <Circle className="mt-0.5 size-5 shrink-0 text-fg-subtle" aria-hidden="true" />}
                <div className="min-w-0">
                    <p className={cx('font-semibold', done ? 'text-fg-muted line-through' : 'text-fg')}>
                        {title}
                        <span className="sr-only">{done ? ' (done)' : ' (to do)'}</span>
                    </p>
                    {!done && <p className="text-sm text-fg-subtle">{description}</p>}
                </div>
            </div>
            {!done && <div className="flex shrink-0 flex-wrap gap-2 sm:justify-end">{actions}</div>}
        </li>
    );
}
