import { useRef, useState } from 'react';
import { Check, Copy, Link2 } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { type CreatedInvite, inviteLink } from '../types';
import { formatExpiresIn } from '../lib/format';
import { Alert, Button, Field, Input, Modal, useToast } from './ui';

interface InviteDialogProps {
    teamId: number;
    onClose: () => void;
    onCreated?: () => void;
}

// Mounted only while open, so a link made last time is gone the next time it opens: each link works for
// one player, so sending the same one twice would only leave the second player stuck.
export default function InviteDialog({ teamId, onClose, onCreated }: InviteDialogProps) {
    const toast = useToast();
    const create = useAction();
    const [link, setLink] = useState<CreatedInvite | null>(null);
    const [copied, setCopied] = useState(false);
    const linkInput = useRef<HTMLInputElement>(null);

    const createLink = async () => {
        const result = await create.run(() => api.post<CreatedInvite>(`/Teams/${teamId}/invites`), 'Failed to make an invite link.');
        if (!result.ok) return;
        setLink(result.data.data);
        setCopied(false);
        onCreated?.();
    };

    const copyLink = async () => {
        if (!link) return;
        try {
            await navigator.clipboard.writeText(inviteLink(link.token));
            setCopied(true);
            toast.success('Invite link copied.');
        } catch {
            // No clipboard access (an old browser, or permission denied): select it for a manual copy.
            linkInput.current?.select();
            toast.error("Couldn't copy automatically. The link is selected, so copy it by hand.");
        }
    };

    return (
        <Modal
            open
            onClose={onClose}
            title="Invite a player"
            size="sm"
            busy={create.isRunning}
            footer={
                link ? (
                    <>
                        <Button variant="ghost" onClick={createLink} loading={create.isRunning} loadingText="Making..." leftIcon={<Link2 className="size-4" aria-hidden="true" />}>
                            Make another link
                        </Button>
                        <Button onClick={onClose}>Done</Button>
                    </>
                ) : (
                    <>
                        <Button variant="ghost" onClick={onClose} disabled={create.isRunning}>Cancel</Button>
                        <Button onClick={createLink} loading={create.isRunning} loadingText="Making..." leftIcon={<Link2 className="size-4" aria-hidden="true" />} data-autofocus>
                            Make invite link
                        </Button>
                    </>
                )
            }
        >
            <div className="flex flex-col gap-4">
                {create.error && <Alert tone="danger">{create.error}</Alert>}
                {!link ? (
                    <p className="text-sm text-fg-muted">
                        Make a link and send it to the player any way you like, on Discord or in a Steam chat. They sign in with Steam or a password and join as a Player. Each link works for one player and expires after 3 days.
                    </p>
                ) : (
                    <>
                        <Field label="Invite link" hint={`Works for one player. ${formatExpiresIn(link.expiresAt)}. Copy it now: it can't be shown again.`}>
                            <Input ref={linkInput} value={inviteLink(link.token)} readOnly onFocus={e => e.currentTarget.select()} data-autofocus />
                        </Field>
                        <div>
                            <Button
                                variant="secondary"
                                onClick={copyLink}
                                leftIcon={copied ? <Check className="size-4" aria-hidden="true" /> : <Copy className="size-4" aria-hidden="true" />}
                            >
                                {copied ? 'Copied' : 'Copy link'}
                            </Button>
                        </div>
                    </>
                )}
            </div>
        </Modal>
    );
}
