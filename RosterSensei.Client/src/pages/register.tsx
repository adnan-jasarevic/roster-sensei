import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import api from '../services/api';
import { signInErrorMessage } from '../services/errors';
import { signIn, takeReturnPath } from '../services/session';
import { useAction } from '../hooks/use-action';
import { DISPLAY_NAME_MAX_LENGTH, DISPLAY_NAME_MIN_LENGTH, PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH, type LoginResponse } from '../types';
import AuthLayout from '../components/auth-layout';
import { Alert, Button, Field, Input, PasswordInput } from '../components/ui';

const textLink = 'font-semibold text-accent-text underline-offset-4 hover:underline';

/** Signing up without Steam. The account is signed in straight away. */
export default function Register() {
    const navigate = useNavigate();
    const register = useAction();

    const [username, setUsername] = useState('');
    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const [confirmPassword, setConfirmPassword] = useState('');
    const [checked, setChecked] = useState(false);

    const tooShort = [...password].length < PASSWORD_MIN_LENGTH;
    const mismatch = confirmPassword !== password;

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        setChecked(true);
        if (tooShort || mismatch) {
            register.reset();
            return;
        }

        const result = await register.run(
            () => api.post<LoginResponse>('/Auth/register', { username: username.trim(), email: email.trim() || null, password }),
            signInErrorMessage("Couldn't create your account. Please try again."),
        );
        if (!result.ok) return;
        signIn(result.data.data.token);
        navigate(takeReturnPath() ?? '/dashboard', { replace: true });
    };

    return (
        <AuthLayout
            title="Sign up with a password"
            subtitle="For players who'd rather not sign in through Steam. You can link Steam later on your Account page."
            footer={<>Already have an account, or want to use Steam? <Link to="/login" className={textLink}>Sign in</Link></>}
        >
            <form onSubmit={handleSubmit} className="flex flex-col gap-4" noValidate>
                {register.error && <Alert tone="danger">{register.error}</Alert>}

                <Field
                    label="Name"
                    hint={`What your teammates see. ${DISPLAY_NAME_MIN_LENGTH} to ${DISPLAY_NAME_MAX_LENGTH} characters. You also sign in with it.`}
                >
                    <Input
                        name="username"
                        value={username}
                        onChange={e => setUsername(e.target.value)}
                        maxLength={DISPLAY_NAME_MAX_LENGTH * 2}
                        autoComplete="username"
                        spellCheck={false}
                        required
                    />
                </Field>

                <Field label="Email" optional hint="Lets you sign in with it instead of your name. Roster Sensei never sends you emails.">
                    <Input type="email" name="email" value={email} onChange={e => setEmail(e.target.value)} autoComplete="email" spellCheck={false} placeholder="you@example.com" />
                </Field>

                <Field
                    label="Password"
                    hint={`At least ${PASSWORD_MIN_LENGTH} characters. A few words you'll remember work well.`}
                    error={checked && tooShort ? `The password must be at least ${PASSWORD_MIN_LENGTH} characters long.` : undefined}
                >
                    <PasswordInput name="new-password" value={password} onChange={e => setPassword(e.target.value)} maxLength={PASSWORD_MAX_LENGTH} autoComplete="new-password" required />
                </Field>

                <Field label="Confirm password" error={checked && !tooShort && mismatch ? "The passwords don't match." : undefined}>
                    <PasswordInput name="confirm-password" value={confirmPassword} onChange={e => setConfirmPassword(e.target.value)} maxLength={PASSWORD_MAX_LENGTH} autoComplete="new-password" required />
                </Field>

                <Alert tone="warning">
                    A forgotten password can't be reset yet. Keep it somewhere safe, and link Steam on your Account page as a backup way to sign in.
                </Alert>

                <Button type="submit" size="lg" fullWidth loading={register.isRunning} loadingText="Creating account...">
                    Create account
                </Button>
            </form>
        </AuthLayout>
    );
}
