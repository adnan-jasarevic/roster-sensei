import { Navigate, useLocation } from 'react-router-dom';
import React from 'react';
import { hasSession, isGuest, isSignedIn, rememberReturnPath, takeReturnPath } from '../services/session';

interface RouteGuardProps {
    children: React.ReactNode;
}

/**
 * Pages for signed-in users. Anyone else is sent to the login page, and comes back here after signing in
 * (that's how an invite link opened while signed out still ends on the join page). Guests may use them too.
 */
export default function PrivateRoute({ children }: RouteGuardProps) {
    const location = useLocation();
    if (!hasSession()) {
        rememberReturnPath(location.pathname + location.search);
        return <Navigate to="/login" replace />;
    }

    return <>{children}</>;
}

/**
 * The login page. Someone who is already signed in goes straight on instead of being asked to sign in
 * again. If their token has expired, the first API call there signs them out and brings them back.
 * A reply from Steam always reaches the login page, which finishes the sign-in itself. A guest going back to
 * it stays in the app; leaving guest mode (Exit or Sign up in the guest bar) is how they get here.
 */
export function SignedOutRoute({ children }: RouteGuardProps) {
    const location = useLocation();
    if (isSignedIn() && !new URLSearchParams(location.search).has('openid.mode')) {
        return <Navigate to={takeReturnPath() ?? '/dashboard'} replace />;
    }
    if (isGuest()) return <Navigate to="/dashboard" replace />;

    return <>{children}</>;
}
