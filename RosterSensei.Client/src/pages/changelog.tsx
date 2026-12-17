import { useEffect, useRef, useState } from 'react';
import { MessageSquarePlus } from 'lucide-react';
import FeedbackModal from '../components/feedback-modal';
import PageHeader, { PageContainer } from '../components/page-header';
import ReleaseNotes from '../components/release-notes';
import { Badge, Button, Card } from '../components/ui';
import { APP_VERSION, CHANGELOG, IS_BETA, markLatestSeen, releaseDate } from '../lib/changelog';

export default function Changelog() {
    // Whoever reads this page has seen what's new, so the popup doesn't need to show it again.
    useEffect(markLatestSeen, []);
    const [showFeedback, setShowFeedback] = useState(false);
    const feedbackRef = useRef<HTMLButtonElement>(null);

    return (
        <PageContainer>
            <PageHeader
                title="Changelog"
                description={IS_BETA
                    ? 'What changed in each version. Roster Sensei is in beta, so things can still move around.'
                    : 'What changed in each version.'}
                actions={
                    <Button ref={feedbackRef} variant="secondary" onClick={() => setShowFeedback(true)} leftIcon={<MessageSquarePlus className="size-4" aria-hidden="true" />}>
                        Suggest something
                    </Button>
                }
            />
            <FeedbackModal open={showFeedback} onClose={() => setShowFeedback(false)} returnFocusRef={feedbackRef} />
            <ol className="flex max-w-3xl flex-col gap-6">
                {CHANGELOG.map(entry => (
                    <li key={entry.version}>
                        <Card aria-labelledby={`release-${entry.version}`}>
                            <header className="flex flex-wrap items-center gap-x-3 gap-y-1 px-5 pt-5">
                                <h2 id={`release-${entry.version}`} className="text-lg font-bold text-fg">
                                    {entry.version}
                                </h2>
                                {entry.version.startsWith('0.') && <Badge tone="warning">Beta</Badge>}
                                {entry.version === APP_VERSION && <Badge tone="accent">Current</Badge>}
                                <time dateTime={entry.date} className="ml-auto text-sm text-fg-subtle tabular-nums">{releaseDate(entry)}</time>
                            </header>
                            <p className="px-5 pt-2 text-sm text-fg-muted">{entry.summary}</p>
                            <div className="px-5 pt-4 pb-5">
                                <ReleaseNotes entry={entry} />
                            </div>
                        </Card>
                    </li>
                ))}
            </ol>
        </PageContainer>
    );
}
