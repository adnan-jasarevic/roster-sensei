import { useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { Sparkles } from 'lucide-react';
import { hasSeenLatest, LATEST_RELEASE, markLatestSeen, VERSION_LABEL } from '../lib/changelog';
import ReleaseNotes from './release-notes';
import { Button, Modal } from './ui';

/**
 * Greets the user the first time they open the app after an update. Shown once per version in
 * each browser; closing it in any way counts as seen.
 */
export default function WhatsNewModal() {
    const { pathname } = useLocation();
    const navigate = useNavigate();
    // Read once: the decision doesn't change while the app is open.
    const [open, setOpen] = useState(() => !hasSeenLatest());

    // The Changelog page already shows all of it, and marks it seen. An invite link is left alone
    // so joining the team comes first; the popup shows on the next page instead.
    if (!open || pathname.startsWith('/changelog') || pathname.startsWith('/join/') || hasSeenLatest()) return null;

    const close = () => {
        markLatestSeen();
        setOpen(false);
    };

    const openChangelog = () => {
        close();
        navigate('/changelog');
    };

    return (
        <Modal
            open
            onClose={close}
            size="lg"
            title={<><Sparkles className="size-5 shrink-0 text-accent-text" aria-hidden="true" />What's new in {VERSION_LABEL}</>}
            description={LATEST_RELEASE.summary}
            footer={
                <>
                    <Button variant="ghost" onClick={openChangelog}>See the changelog</Button>
                    <Button onClick={close} data-autofocus>Got it</Button>
                </>
            }
        >
            <ReleaseNotes entry={LATEST_RELEASE} />
        </Modal>
    );
}
