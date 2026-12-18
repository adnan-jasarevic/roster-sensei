import { useEffect, useRef, useState, type FormEvent, type RefObject } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { ChartNoAxesColumn, Inbox } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { Alert, Button, Field, Modal, Textarea, useToast } from './ui';

/** Same limit as the API (FeedbackLimits.MaxMessageLength). */
export const MAX_FEEDBACK_LENGTH = 1000;

interface FeedbackModalProps {
    open: boolean;
    onClose: () => void;
    returnFocusRef?: RefObject<HTMLElement | null>;
}

export default function FeedbackModal({ open, onClose, returnFocusRef }: FeedbackModalProps) {
    const { pathname } = useLocation();
    const toast = useToast();
    const send = useAction();
    const [message, setMessage] = useState('');
    const [isAdmin, setIsAdmin] = useState(false);

    // Asked once the form is first opened. 404 for everyone but the admin.
    const asked = useRef(false);
    useEffect(() => {
        if (!open || asked.current) return;
        asked.current = true;
        api.get('/feedback/admin').then(() => setIsAdmin(true), () => undefined);
    }, [open]);

    const close = () => {
        send.reset();
        onClose();
    };

    const handleSubmit = async (e: FormEvent) => {
        e.preventDefault();
        const text = message.trim();
        if (!text) return;
        const result = await send.run(
            () => api.post<{ message: string }>('/feedback', { message: text, page: pathname }),
            "Couldn't send your feedback. Please try again.",
        );
        if (!result.ok) return;
        toast.success(result.data.data.message);
        setMessage('');
        onClose();
    };

    return (
        <Modal
            open={open}
            onClose={close}
            title="Send feedback"
            description="A bug, an idea, something that's annoying? Tell us."
            size="sm"
            busy={send.isRunning}
            closeOnBackdrop={false}
            returnFocusRef={returnFocusRef}
            footer={
                <>
                    <Button variant="ghost" onClick={close} disabled={send.isRunning}>Cancel</Button>
                    <Button type="submit" form="feedback-form" disabled={!message.trim()} loading={send.isRunning} loadingText="Sending...">Send</Button>
                </>
            }
        >
            <form id="feedback-form" onSubmit={handleSubmit} className="flex flex-col gap-4">
                {send.error && <Alert tone="danger">{send.error}</Alert>}
                <Field label="Your feedback" hint={`${message.length}/${MAX_FEEDBACK_LENGTH}`}>
                    <Textarea value={message} onChange={e => setMessage(e.target.value)} rows={5} maxLength={MAX_FEEDBACK_LENGTH} data-autofocus />
                </Field>
                {isAdmin && (
                    <div className="flex flex-wrap gap-x-6 gap-y-3">
                        <Link to="/feedback" onClick={close} className="inline-flex items-center gap-2 text-sm font-semibold text-accent-text hover:underline">
                            <Inbox className="size-4" aria-hidden="true" /> Open the feedback inbox
                        </Link>
                        <Link to="/admin/stats" onClick={close} className="inline-flex items-center gap-2 text-sm font-semibold text-accent-text hover:underline">
                            <ChartNoAxesColumn className="size-4" aria-hidden="true" /> See usage
                        </Link>
                    </div>
                )}
            </form>
        </Modal>
    );
}
