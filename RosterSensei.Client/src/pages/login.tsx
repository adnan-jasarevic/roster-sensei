import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Compass, LogIn } from 'lucide-react';
import api from '../services/api';
import { signInErrorMessage } from '../services/errors';
import { signIn, takeReturnPath } from '../services/session';
import { enterGuestMode } from '../services/guest-mode';
import { useAction } from '../hooks/use-action';
import { readSteamReply } from '../lib/steam-reply';
import { type LoginResponse, type SteamSignInStarted } from '../types';
import AuthLayout from '../components/auth-layout';
import { Alert, Button, Field, Input, LoadingRegion, PasswordInput, Skeleton } from '../components/ui';

const textLink = 'font-semibold text-accent-text underline-offset-4 hover:underline';

export default function Login() {
    const navigate = useNavigate();
    const [searchParams] = useSearchParams();
    const start = useAction();
    const complete = useAction();
    const passwordLogin = useAction();
    const guest = useAction();

    const [login, setLogin] = useState('');
    const [password, setPassword] = useState('');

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

    const handleSteamSignIn = async () => {
        passwordLogin.reset();
        const returnUrl = `${window.location.origin}/login`;
        const result = await start.run(
            () => api.post<SteamSignInStarted>('/Auth/steam', { returnUrl }),
            signInErrorMessage('Failed to start Steam sign-in.'),
        );
        // Leaves the app for steamcommunity.com; Steam sends the user back to returnUrl.
        if (result.ok) window.location.assign(result.data.data.redirectUrl);
    };

    const handlePasswordSignIn = async (event: FormEvent) => {
        event.preventDefault();
        start.reset();
        complete.reset();
        const result = await passwordLogin.run(
            () => api.post<LoginResponse>('/Auth/login', { login: login.trim(), password }),
            signInErrorMessage('Wrong name, email or password.'),
        );
        if (!result.ok) return;
        signIn(result.data.data.token);
        navigate(takeReturnPath() ?? '/dashboard', { replace: true });
    };

    // Guest mode: a sample team that lives in this tab only. Nothing is sent to the server.
    const handleTryAsGuest = async () => {
        const result = await guest.run(enterGuestMode, "Couldn't open the sample team. Check your connection and try again.");
        if (result.ok) navigate('/dashboard');
    };

    const isFinishing = complete.isRunning || (complete.status === 'idle' && searchParams.has('openid.mode'));

    return (
        <AuthLayout
            title="Sign in"
            subtitle="Use your Steam account, or the name and password you signed up with."
            footer={<>New here? Your first Steam sign-in creates your account, or <Link to="/register" className={textLink}>sign up with a password</Link>.</>}
        >
            {isFinishing ? (
                <LoadingRegion label="Finishing Steam sign-in" className="flex flex-col gap-3">
                    <Skeleton className="h-4 w-2/3" />
                    <Skeleton className="h-12 w-full" />
                </LoadingRegion>
            ) : (
                <div className="flex flex-col gap-6">
                    <div className="flex flex-col gap-4">
                        {complete.error && <Alert tone="danger">{complete.error}</Alert>}
                        {start.error && <Alert tone="danger">{start.error}</Alert>}

                        <Button
                            size="lg"
                            fullWidth
                            onClick={handleSteamSignIn}
                            loading={start.isRunning}
                            loadingText="Opening Steam..."
                            leftIcon={<LogIn className="size-5" aria-hidden="true" />}
                        >
                            Sign in with Steam
                        </Button>
                        <p className="text-center text-xs text-fg-subtle">Steam only tells us your public Steam ID. Roster Sensei never sees your Steam password.</p>
                    </div>

                    <div className="flex items-center gap-3 text-xs font-semibold tracking-wide text-fg-subtle uppercase" aria-hidden="true">
                        <span className="h-px flex-1 bg-line" />
                        or
                        <span className="h-px flex-1 bg-line" />
                    </div>

                    <form onSubmit={handlePasswordSignIn} className="flex flex-col gap-4" aria-label="Sign in with a password">
                        {passwordLogin.error && <Alert tone="danger">{passwordLogin.error}</Alert>}

                        <Field label="Name or email">
                            <Input name="username" value={login} onChange={e => setLogin(e.target.value)} autoComplete="username" spellCheck={false} autoCapitalize="none" required />
                        </Field>

                        <Field
                            label="Password"
                            hint="Forgot it? Passwords can't be reset yet. If you linked Steam, sign in with Steam instead."
                        >
                            <PasswordInput name="password" value={password} onChange={e => setPassword(e.target.value)} autoComplete="current-password" required />
                        </Field>

                        <Button type="submit" variant="secondary" size="lg" fullWidth loading={passwordLogin.isRunning} loadingText="Signing in...">
                            Sign in with password
                        </Button>
                    </form>

                    <div className="flex flex-col gap-2 border-t border-line pt-6">
                        {guest.error && <Alert tone="danger">{guest.error}</Alert>}
                        <Button
                            variant="ghost"
                            size="lg"
                            fullWidth
                            onClick={handleTryAsGuest}
                            loading={guest.isRunning}
                            loadingText="Opening the sample team..."
                            leftIcon={<Compass className="size-5" aria-hidden="true" />}
                        >
                            Try it without signing in
                        </Button>
                        <p className="text-center text-xs text-fg-subtle">Look around a sample team with a short tour. Nothing you change is saved.</p>
                    </div>
                </div>
            )}
        </AuthLayout>
    );
}
