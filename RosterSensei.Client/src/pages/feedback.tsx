import { useState } from 'react';
import { Navigate } from 'react-router-dom';
import axios from 'axios';
import { Inbox, Trash2 } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { formatDateTime } from '../lib/format';
import { type FeedbackItem } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { Card, ConfirmDialog, EmptyState, ErrorState, IconButton, LoadingRegion, Skeleton, useToast } from '../components/ui';

// The admin's feedback inbox. The API answers 404 to everyone else, who are sent back to the dashboard.

// Null when the API says 404: this user isn't the admin.
const loadInbox: ResourceLoader<FeedbackItem[] | null> = signal =>
    api.get<FeedbackItem[]>('/feedback/inbox', { signal }).then(
        response => response.data,
        (err: unknown) => {
            if (axios.isAxiosError(err) && err.response?.status === 404) return null;
            throw err;
        },
    );

export default function FeedbackInbox() {
    const toast = useToast();
    const { data, error, isLoading, isFetching, reload } = useResource(loadInbox, 'Failed to load the feedback.');
    const [deleted, setDeleted] = useState<number[]>([]);
    const [toDelete, setToDelete] = useState<FeedbackItem | null>(null);
    const remove = useAction();

    if (data === null) return <Navigate to="/dashboard" replace />;

    const items = (data ?? []).filter(item => !deleted.includes(item.id));

    const handleDelete = async () => {
        if (!toDelete) return;
        const result = await remove.run(() => api.delete(`/feedback/${toDelete.id}`), "Couldn't delete the feedback.");
        if (!result.ok && result.httpStatus !== 404) return;
        setDeleted(ids => [...ids, toDelete.id]);
        setToDelete(null);
        toast.success('Feedback deleted.');
    };

    return (
        <PageContainer>
            <PageHeader title="Feedback" description="What people sent from the feedback form, newest first." />

            {isLoading ? (
                <LoadingRegion label="Loading feedback" className="space-y-3">
                    <Skeleton className="h-24 w-full" />
                    <Skeleton className="h-24 w-full" />
                </LoadingRegion>
            ) : error && !data ? (
                <ErrorState message={error} onRetry={reload} retrying={isFetching} />
            ) : items.length === 0 ? (
                <Card><EmptyState icon={<Inbox />} title="No feedback yet" description="Messages from the feedback form show up here." /></Card>
            ) : (
                <ul className="flex flex-col gap-3">
                    {items.map(item => (
                        <li key={item.id}>
                            <Card className="flex gap-3 p-4">
                                <div className="min-w-0 flex-1">
                                    <p className="text-sm text-fg-muted">
                                        <span className="font-semibold text-fg">{item.steamName || item.username}</span>
                                        {item.steamName && item.steamName !== item.username && <> ({item.username})</>}
                                        {' · '}{formatDateTime(item.createdAt)}
                                        {item.page && <> · <span className="text-fg-subtle">{item.page}</span></>}
                                    </p>
                                    <p className="mt-2 break-words whitespace-pre-wrap text-fg">{item.message}</p>
                                </div>
                                <IconButton
                                    label="Delete feedback"
                                    onClick={() => { remove.reset(); setToDelete(item); }}
                                    icon={<Trash2 className="size-5" aria-hidden="true" />}
                                    className="shrink-0"
                                />
                            </Card>
                        </li>
                    ))}
                </ul>
            )}

            <ConfirmDialog
                open={toDelete != null}
                onClose={() => setToDelete(null)}
                onConfirm={handleDelete}
                title="Delete this feedback?"
                confirmLabel="Delete"
                busyLabel="Deleting..."
                busy={remove.isRunning}
                error={remove.error}
                tone="danger"
            >
                It's removed for good.
            </ConfirmDialog>
        </PageContainer>
    );
}
