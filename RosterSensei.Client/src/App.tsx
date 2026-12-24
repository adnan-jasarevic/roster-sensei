import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import Login from './pages/login';
import Register from './pages/register';
import Dashboard from './pages/dashboard';
import TeamRoster from './pages/teamroster';
import Matches from './pages/matches';
import Opponents from './pages/opponents';
import Account from './pages/account';
import Join from './pages/join';
import Privacy from './pages/privacy';
import Changelog from './pages/changelog';
import PrivateRoute, { SignedOutRoute } from './components/private-route';
import MapPool from './pages/map-pool';
import AppLayout from './components/app-layout';
import StratSheetsProvider from './components/strat-sheets-provider';
import ServerWakeScreen from './components/server-wake-screen';

// Recharts and react-big-calendar are large, so these pages are only loaded when opened.
const Statistics = lazy(() => import('./pages/statistics'));
const Stratbook = lazy(() => import('./pages/stratbook'));
const CheatSheet = lazy(() => import('./pages/cheat-sheet'));
const CalendarPage = lazy(() => import('./pages/calendar'));
const AvailabilityPage = lazy(() => import('./pages/availability'));
const FeedbackInbox = lazy(() => import('./pages/feedback'));
const AdminStats = lazy(() => import('./pages/admin-stats'));

// A live gallery of the design system. Vite strips it, and the page's code, from production builds.
const UiKit = import.meta.env.DEV ? lazy(() => import('./pages/ui-kit')) : null;

function App() {
    return (
        <>
            <ServerWakeScreen />
            <BrowserRouter>
                <Routes>
                    {/* public routes: a signed-in user is sent on to the dashboard */}
                    <Route path="/" element={<Navigate to="/login" replace />} />
                    <Route path="/login" element={<SignedOutRoute><Login /></SignedOutRoute>} />
                    {/* Signing up with a password. With Steam, the first sign-in on /login makes the account. */}
                    <Route path="/register" element={<SignedOutRoute><Register /></SignedOutRoute>} />
                    {/* open to everyone, signed in or not */}
                    <Route path="/privacy" element={<Privacy />} />
                    {UiKit && <Route path="/ui-kit" element={<Suspense><UiKit /></Suspense>} />}

                    {/* private routes */}
                    <Route
                        element={
                            <PrivateRoute>
                                <StratSheetsProvider>
                                    <AppLayout />
                                </StratSheetsProvider>
                            </PrivateRoute>
                        }
                    >
                        <Route path="/dashboard" element={<Dashboard />} />
                        <Route path="/team" element={<TeamRoster />} />
                        <Route path="/matches" element={<Matches />} />
                        <Route path="/matches/opponents/:opponentId?" element={<Opponents />} />
                        <Route path="/map-pool" element={<MapPool />} />
                        <Route path="/stratbook" element={<Stratbook />} />
                        <Route path="/stratbook/cheat-sheet" element={<CheatSheet />} />
                        <Route path="/calendar" element={<CalendarPage />} />
                        <Route path="/availability" element={<AvailabilityPage />} />
                        <Route path="/statistics" element={<Statistics />} />
                        <Route path="/account" element={<Account />} />
                        <Route path="/join/:token" element={<Join />} />
                        <Route path="/feedback" element={<FeedbackInbox />} />
                        <Route path="/admin/stats" element={<AdminStats />} />
                        <Route path="/changelog" element={<Changelog />} />

                        {/* fallback */}
                        <Route path="*" element={<Navigate to="/dashboard" replace />} />
                    </Route>

                    <Route path="*" element={<Navigate to="/login" replace />} />
                </Routes>
            </BrowserRouter>
        </>
    );
}

export default App;
