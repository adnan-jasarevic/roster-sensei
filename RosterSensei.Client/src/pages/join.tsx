import { useCallback } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import axios from 'axios';
import { Link2Off, UserPlus, Users } from 'lucide-react';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { useLayoutContext } from '../components/layout-context';
import { formatExpiresIn } from '../lib/format';
import { type InvitePreview, type JoinedTeam } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { Alert, Button, Card, EmptyState, ErrorState, LinkButton, LoadingRegion, Skeleton, useToast } from '../components/ui';

// What a 404 from the join endpoints means: the link was used, canceled, expired or never existed.
const LINK_NOT_VALID = "This invite link isn't valid anymore. Ask the team for a new one.";

/** The page an invite link opens. Signed-out visitors sign in first and come back here. */
export default function Join() {
    const { token = '' } = useParams();
    const navigate = useNavigate();
    const toast = useToast();
    const { selectTeam, reloadTeams } = useLayoutContext();

    const load = useCallback<ResourceLoader<InvitePreview | null>>(
        signal => api.get<InvitePreview>(`/Teams/join/${encodeURIComponent(token)}`, { signal })
            .then(response => response.data)
            // A link that isn't valid is an answer, not a failure to load, so it gets its own screen.
            .catch(error => {
                if (axios.isAxiosError(error) && error.response?.status === 404) return null;
                throw error;
            }),
        [token],
    );
    const { data: invite, error, isLoading, isFetching, reload } = useResource(load, 'Failed to load this invite.');
    const join = useAction();

    const handleJoin = async () => {
        const result = await join.run(
            () => api.post<JoinedTeam>(`/Teams/join/${encodeURIComponent(token)}`),
            err => axios.isAxiosError(err) && err.response?.status === 404 ? LINK_NOT_VALID : getApiErrorMessage(err, 'Failed to join the team.'),
        );
        if (!result.ok) return;
        toast.success(`You joined ${result.data.data.teamName}.`);
        reloadTeams();
        selectTeam(result.data.data.teamId);
        navigate('/team', { replace: true });
    };

    const openTeam = (teamId: number) => {
        selectTeam(teamId);
        navigate('/team', { replace: true });
    };

    return (
        <PageContainer>
            <PageHeader title="Join a team" description="Someone sent you an invite link." />
            <Card className="mx-auto max-w-lg">
                <div className="px-5 py-6">
                    {isLoading ? (
                        <LoadingRegion label="Loading the invite" className="space-y-3">
                            <Skeleton className="h-6 w-1/2" />
                            <Skeleton className="h-4 w-2/3" />
                            <Skeleton className="h-11 w-32" />
                        </LoadingRegion>
                    ) : error && invite === undefined ? (
                        <ErrorState compact title="Couldn't load the invite" message={error} onRetry={reload} retrying={isFetching} />
                    ) : !invite ? (
                        <EmptyState
                            compact
                            icon={<Link2Off />}
                            title="This invite link doesn't work"
                            description="It was already used, canceled, or it expired. Invite links work once and for 72 hours. Ask the team for a new one."
                            action={<LinkButton to="/dashboard" variant="secondary">Go to the dashboard</LinkButton>}
                        />
                    ) : (
                        <div className="flex flex-col gap-4">
                            <div className="flex items-start gap-3">
                                <span aria-hidden="true" className="flex size-11 shrink-0 items-center justify-center rounded-full bg-accent-soft text-accent-text">
                                    <Users className="size-5" />
                                </span>
                                <div className="min-w-0">
                                    <h2 className="text-lg font-bold break-words text-fg">{invite.teamName}</h2>
                                    <p className="text-sm text-fg-muted">Invited by <span className="font-medium text-fg">{invite.senderUsername}</span></p>
                                    <p className="text-xs text-fg-subtle">{formatExpiresIn(invite.expiresAt)}</p>
                                </div>
                            </div>

                            {join.error && <Alert tone="danger">{join.error}</Alert>}

                            {invite.alreadyMember ? (
                                <>
                                    <Alert tone="info">You're already on this team. The link still works for the player it was meant for.</Alert>
                                    <div>
                                        <Button variant="secondary" onClick={() => openTeam(invite.teamId)}>Open the team</Button>
                                    </div>
                                </>
                            ) : (
                                <>
                                    <p className="text-sm text-fg-muted">You'll join as a Player. The team's managers can change your role later.</p>
                                    <div>
                                        <Button onClick={handleJoin} loading={join.isRunning} loadingText="Joining..." leftIcon={<UserPlus className="size-4" aria-hidden="true" />}>
                                            Join {invite.teamName}
                                        </Button>
                                    </div>
                                </>
                            )}
                        </div>
                    )}
                </div>
            </Card>
        </PageContainer>
    );
}
