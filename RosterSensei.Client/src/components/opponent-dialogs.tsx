import { useState, type FormEvent } from 'react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { recordText } from '../lib/opponents';
import type { Opponent, UpdateOpponentRequest } from '../types';
import { Alert, Button, Field, Input, Modal, Select } from './ui';

interface RenameOpponentModalProps {
    teamId: number;
    opponent: Opponent;
    onClose: () => void;
    onSaved: () => void;
    /** The page behind the dialog is out of date. */
    onStale: () => void;
}

export function RenameOpponentModal({ teamId, opponent: current, onClose, onSaved, onStale }: RenameOpponentModalProps) {
    // The opponent as it was when the dialog opened, so a save over someone else's change is refused.
    const [opponent] = useState(current);
    const [name, setName] = useState(opponent.name);
    const [showError, setShowError] = useState(false);
    const save = useAction();
    const isEmpty = !name.trim();

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        setShowError(isEmpty);
        if (isEmpty) return;
        const request: UpdateOpponentRequest = { name: name.trim(), notes: opponent.notes, version: opponent.version };
        const result = await save.run(() => api.put(`/Opponents/${teamId}/${opponent.id}`, request), 'Failed to rename the opponent.');
        if (result.ok) onSaved();
        else if (result.httpStatus === 404 || result.httpStatus === 409) onStale();
    };

    return (
        <Modal
            open
            onClose={onClose}
            title={`Rename ${opponent.name}`}
            size="sm"
            busy={save.isRunning}
            closeOnBackdrop={false}
            footer={
                <>
                    <Button variant="ghost" onClick={onClose} disabled={save.isRunning}>Cancel</Button>
                    <Button type="submit" form="rename-opponent" loading={save.isRunning} loadingText="Saving...">Rename</Button>
                </>
            }
        >
            <form id="rename-opponent" onSubmit={handleSubmit} noValidate className="flex flex-col gap-4">
                {save.error && <Alert tone="danger">{save.error}</Alert>}
                <Field
                    label="Name"
                    required
                    error={showError && isEmpty ? "Enter the opponent's name." : undefined}
                    hint={`Their matches get the new name too. New matches vs ${opponent.name} still count for them.`}
                >
                    <Input value={name} onChange={e => setName(e.target.value)} maxLength={100} autoComplete="off" data-autofocus />
                </Field>
            </form>
        </Modal>
    );
}

interface MergeOpponentModalProps {
    teamId: number;
    opponent: Opponent;
    /** Every other opponent of the team. At least one. */
    others: Opponent[];
    onClose: () => void;
    onMerged: (into: Opponent) => void;
    onStale: () => void;
}

const NOT_PICKED = 0;

export function MergeOpponentModal({ teamId, opponent, others, onClose, onMerged, onStale }: MergeOpponentModalProps) {
    const [intoId, setIntoId] = useState(NOT_PICKED);
    const [showError, setShowError] = useState(false);
    const merge = useAction();
    const into = others.find(o => o.id === intoId);

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        setShowError(!into);
        if (!into) return;
        const result = await merge.run(() => api.post(`/Opponents/${teamId}/${opponent.id}/merge`, { intoOpponentId: into.id }), 'Failed to merge the opponents.');
        if (result.ok) onMerged(into);
        else if (result.httpStatus === 404) onStale();
    };

    return (
        <Modal
            open
            onClose={onClose}
            title={`Merge ${opponent.name}`}
            description="For one team that is listed under two names."
            size="sm"
            busy={merge.isRunning}
            closeOnBackdrop={false}
            footer={
                <>
                    <Button variant="ghost" onClick={onClose} disabled={merge.isRunning}>Cancel</Button>
                    <Button type="submit" form="merge-opponent" loading={merge.isRunning} loadingText="Merging...">Merge</Button>
                </>
            }
        >
            <form id="merge-opponent" onSubmit={handleSubmit} noValidate className="flex flex-col gap-4">
                {merge.error && <Alert tone="danger">{merge.error}</Alert>}
                <Field label="Same team as" required error={showError && !into ? 'Pick an opponent.' : undefined}>
                    <Select
                        value={intoId}
                        onChange={setIntoId}
                        options={[
                            ...(into ? [] : [{ value: NOT_PICKED, label: 'Pick an opponent' }]),
                            ...others.map(o => ({ value: o.id, label: o.name, hint: recordText(o) })),
                        ]}
                    />
                </Field>
                <p className="text-sm break-words text-fg-muted">
                    {into
                        ? `Matches and notes of ${opponent.name} move to ${into.name}, which keeps its name. New matches vs ${opponent.name} will count for ${into.name}. This can't be undone.`
                        : `The one you pick keeps its name, and gets the matches and notes of ${opponent.name}.`}
                </p>
            </form>
        </Modal>
    );
}
