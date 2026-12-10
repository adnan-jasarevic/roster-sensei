import { useEffect, useRef } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import axios from 'axios';
import { LogIn } from 'lucide-react';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { signIn, takeReturnPath } from '../services/session';
import { useAction } from '../hooks/use-action';
import { type LoginResponse, type SteamSignInStarted } from '../types';
import AuthLayout from '../components/auth-layout';
import { Alert, Button, LoadingRegion, Skeleton } from '../components/ui';

const signInErrorMessage = (fallback: string) => (err: unknown) => {
    if (axios.isAxiosError(err) && !err.response) return "Can't reach the server. Check your connection and try again.";
    if (axios.isAxiosError(err) && err.response && err.response.status >= 500) return 'Something went wrong on our side. Please try again.';
    return getApiErrorMessage(err, fallback);
};

/** The openid.* fields Steam added to the URL when it sent the user back, or null when it didn't. */
function readSteamReply(params: URLSearchParams): Record<string, string> | null {
    if (!params.has('openid.mode')) return null;
    const reply: Record<string, string> = {};
    params.forEach((value, key) => {
        if (key.startsWith('openid.')) reply[key] = value;
    });
    return reply;
}

export default function Login() {
    const navigate = useNavigate();
    const [searchParams] = useSearchParams();
    const start = useAction();
    const complete = useAction();

    // Coming back from Steam: finish the sign-in once. The ref survives StrictMode's second effect run,
    // and the reply is single-use on the server, so sending it twice would only show a false error.
    const handledReply = useRef(false);
    useEffect(() => {
        const reply = readSteamReply(searchParams);
        if (!reply || handledReply.current) return;
        handledReply.current = true;
        // Clean the address bar right away, so a reload or a shared link doesn't resend the reply.
        navigate('/login', { replace: true });

        void complete
            .run(
                () => api.post<LoginResponse>('/Auth/steam/complete', { parameters: reply }),
                signInErrorMessage("Steam couldn't confirm this sign-in. Please try again."),
            )
            .then(result => {
                if (!result.ok) return;
                signIn(result.data.data.token);
                navigate(takeReturnPath() ?? '/dashboard', { replace: true });
            });
        // Runs for the URL Steam returned to; the other values are stable.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [searchParams]);

    const handleSignIn = async () => {
        const returnUrl = `${window.location.origin}/login`;
        const result = await start.run(
            () => api.post<SteamSignInStarted>('/Auth/steam', { returnUrl }),
            signInErrorMessage('Failed to start Steam sign-in.'),
        );
        // Leaves the app for steamcommunity.com; Steam sends the user back to returnUrl.
        if (result.ok) window.location.assign(result.data.data.redirectUrl);
    };

    const isFinishing = complete.isRunning || (complete.status === 'idle' && searchParams.has('openid.mode'));

    return (
        <AuthLayout
            title="Sign in"
            subtitle="Roster Sensei uses your Steam account. Your first sign-in creates your account."
            footer={<>Steam only tells us your public Steam ID. Roster Sensei never sees your Steam password.</>}
        >
            {isFinishing ? (
                <LoadingRegion label="Finishing Steam sign-in" className="flex flex-col gap-3">
                    <Skeleton className="h-4 w-2/3" />
                    <Skeleton className="h-12 w-full" />
                </LoadingRegion>
            ) : (
                <div className="flex flex-col gap-4">
                    {complete.error && <Alert tone="danger">{complete.error}</Alert>}
                    {start.error && <Alert tone="danger">{start.error}</Alert>}

                    <Button
                        size="lg"
                        fullWidth
                        onClick={handleSignIn}
                        loading={start.isRunning}
                        loadingText="Opening Steam..."
                        leftIcon={<LogIn className="size-5" aria-hidden="true" />}
                    >
                        Sign in with Steam
                    </Button>
                </div>
            )}
        </AuthLayout>
    );
}
