import { useState } from 'react';
import { Navigate } from 'react-router-dom';
import axios from 'axios';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis, type TooltipContentProps } from 'recharts';
import type { NameType, ValueType } from 'recharts/types/component/DefaultTooltipContent';
import { Activity, FileVideo, UserPlus, Users, UsersRound } from 'lucide-react';
import api from '../services/api';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { formatShortDate } from '../lib/format';
import { type AdminStats, type DailyCount } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { PanelSkeleton, StatsSkeleton } from '../components/page-skeletons';
import { Card, CardHeader, EmptyState, ErrorState, LoadingRegion, SegmentedControl, StatGrid, StatTile } from '../components/ui';

// How the app is being used, for the admin only. The API answers 404 to everyone else, who are sent back
// to the dashboard.

// Null when the API says 404: this user isn't the admin.
const loadStats: ResourceLoader<AdminStats | null> = signal =>
    api.get<AdminStats>('/admin/stats', { signal }).then(
        response => response.data,
        (err: unknown) => {
            if (axios.isAxiosError(err) && err.response?.status === 404) return null;
            throw err;
        },
    );

type Range = 'days' | 'weeks';

const RANGES: { value: Range; label: string }[] = [
    { value: 'days', label: '30 days' },
    { value: 'weeks', label: '12 weeks' },
];

interface Bucket {
    label: string;
    count: number;
}

// The dates are whole days without a time; this keeps them on the same day in every time zone.
const dayLabel = (date: string) => formatShortDate(`${date}T00:00:00`);

const sum = (days: DailyCount[]) => days.reduce((total, day) => total + day.count, 0);

/** The last 30 days one by one, or all 12 weeks as 7-day blocks that end today. */
function toBuckets(signUps: DailyCount[], range: Range): Bucket[] {
    if (range === 'days') return signUps.slice(-30).map(day => ({ label: dayLabel(day.date), count: day.count }));
    const weeks: Bucket[] = [];
    for (let i = 0; i < signUps.length; i += 7) {
        const week = signUps.slice(i, i + 7);
        weeks.push({ label: `${dayLabel(week[0].date)} to ${dayLabel(week[week.length - 1].date)}`, count: sum(week) });
    }
    return weeks;
}

const signUpCount = (count: number) => `${count} ${count === 1 ? 'sign-up' : 'sign-ups'}`;

function SignUpTooltip({ active, payload }: TooltipContentProps<ValueType, NameType>) {
    if (!active || !payload?.length) return null;
    const bucket = payload[0].payload as Bucket;
    return (
        <div className="rounded-md border border-line bg-raised px-3 py-2 text-xs shadow-overlay">
            <p className="mb-1 font-bold text-fg">{bucket.label}</p>
            <p className="text-fg-muted">{signUpCount(bucket.count)}</p>
        </div>
    );
}

const tickStyle = { fill: 'var(--rs-fg-muted)', fontSize: 12 };

function SignUpsCard({ stats }: { stats: AdminStats }) {
    const [range, setRange] = useState<Range>('days');
    const buckets = toBuckets(stats.signUps, range);
    const total = buckets.reduce((all, bucket) => all + bucket.count, 0);
    const period = range === 'days' ? 'the last 30 days' : 'the last 12 weeks';
    const undated = stats.accountsWithoutDate;

    return (
        <Card>
            <CardHeader
                title="Sign-ups"
                description={`${signUpCount(total)} in ${period}. Days are in UTC.`}
                action={<SegmentedControl label="Period" hideLabel value={range} options={RANGES} onChange={setRange} />}
            />
            <div className="px-3 pb-5 sm:px-5">
                {total === 0 ? (
                    <EmptyState compact icon={<UserPlus />} title={`No sign-ups in ${period}`} description="New accounts show up here the day they're made." />
                ) : (
                    <figure aria-label={`Sign-ups in ${period}`}>
                        <ResponsiveContainer width="100%" height={260}>
                            <BarChart data={buckets} margin={{ top: 8, right: 8, bottom: 0, left: 0 }} barCategoryGap={2}>
                                <CartesianGrid vertical={false} stroke="var(--rs-chart-grid)" />
                                <XAxis
                                    dataKey="label"
                                    // A week is named by its first day here; the tooltip has the whole week.
                                    tickFormatter={(label: string) => label.split(' to ')[0]}
                                    stroke="var(--rs-chart-grid)"
                                    tick={tickStyle}
                                    minTickGap={16}
                                />
                                <YAxis allowDecimals={false} width={36} stroke="var(--rs-chart-grid)" tick={tickStyle} />
                                <Tooltip content={SignUpTooltip} cursor={{ fill: 'var(--rs-hover)', stroke: 'none' }} />
                                <Bar dataKey="count" fill="var(--rs-chart-series)" maxBarSize={24} radius={[4, 4, 0, 0]} isAnimationActive={false} />
                            </BarChart>
                        </ResponsiveContainer>
                        <figcaption className="sr-only">
                            <ul>
                                {buckets.filter(bucket => bucket.count > 0).map(bucket => (
                                    <li key={bucket.label}>{bucket.label}: {signUpCount(bucket.count)}</li>
                                ))}
                            </ul>
                        </figcaption>
                    </figure>
                )}
                {undated > 0 && (
                    <p className="mt-3 px-2 text-sm text-fg-subtle">
                        {undated === 1 ? '1 older account has' : `${undated} older accounts have`} no sign-up date and can't be shown here.
                    </p>
                )}
            </div>
        </Card>
    );
}

export default function AdminStatsPage() {
    const { data, error, isLoading, isFetching, reload } = useResource(loadStats, 'Failed to load the stats.');

    if (data === null) return <Navigate to="/dashboard" replace />;

    return (
        <PageContainer>
            <PageHeader title="Usage" description="How Roster Sensei is being used. Only you can see this page." />

            {isLoading ? (
                <LoadingRegion label="Loading usage" className="flex flex-col gap-6">
                    <StatsSkeleton />
                    <PanelSkeleton height="h-80" />
                </LoadingRegion>
            ) : !data ? (
                <ErrorState message={error} onRetry={reload} retrying={isFetching} />
            ) : (
                <div className="flex flex-col gap-6">
                    <div>
                        <StatGrid>
                            <StatTile label="Accounts" value={data.accounts} icon={<Users />} />
                            <StatTile label="Teams" value={data.teams} icon={<UsersRound />} />
                            <StatTile label="Active teams" value={data.activeTeams7Days} hint={`in 7 days, ${data.activeTeams30Days} in 30 days`} icon={<Activity />} />
                            <StatTile label="Demos" value={data.demos} hint={`${data.demos30Days} in 30 days`} icon={<FileVideo />} />
                        </StatGrid>
                        <p className="mt-3 max-w-[75ch] text-sm text-fg-subtle">
                            A team is active when someone adds an event, a match or a demo, or changes their availability.
                            What a linked calendar adds on its own doesn't count.
                        </p>
                    </div>
                    <SignUpsCard stats={data} />
                </div>
            )}
        </PageContainer>
    );
}
