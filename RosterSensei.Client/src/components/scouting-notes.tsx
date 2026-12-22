import { useRef, useState, type FormEvent } from 'react';
import { NotebookPen, Pencil } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import type { Opponent, UpdateOpponentRequest } from '../types';
import { Alert, Button, Card, CardHeader, EmptyState, Field, Textarea } from './ui';

const MAX_NOTES_LENGTH = 4000;

interface ScoutingNotesProps {
    teamId: number;
    opponent: Opponent;
    canEdit: boolean;
    onSaved: () => void;
    /** The page is out of date: someone else changed or merged the opponent. */
    onStale: () => void;
}

/** What the team knows about an opponent, edited in place. */
export default function ScoutingNotes({ teamId, opponent, canEdit, onSaved, onStale }: ScoutingNotesProps) {
    // The opponent the edit started from. Null while only reading.
    const [editing, setEditing] = useState<Opponent | null>(null);
    const cardRef = useRef<HTMLElement>(null);

    // The form is gone after this, so focus goes to the card instead of being lost.
    const stopEditing = () => {
        setEditing(null);
        cardRef.current?.focus({ preventScroll: true });
    };

    return (
        <Card ref={cardRef} tabIndex={-1} aria-label="Scouting notes" className="outline-none">
            <CardHeader
                title="Scouting notes"
                action={canEdit && !editing && opponent.notes && (
                    <Button size="sm" variant="ghost" onClick={() => setEditing(opponent)} leftIcon={<Pencil className="size-4" aria-hidden="true" />} aria-label="Edit scouting notes">
                        Edit
                    </Button>
                )}
            />
            {editing ? (
                <NotesForm
                    teamId={teamId}
                    opponent={editing}
                    onCancel={stopEditing}
                    onSaved={() => {
                        stopEditing();
                        onSaved();
                    }}
                    onStale={onStale}
                />
            ) : opponent.notes ? (
                <p className="max-w-prose px-5 pb-5 text-sm leading-relaxed break-words whitespace-pre-wrap text-fg">{opponent.notes}</p>
            ) : (
                <EmptyState
                    compact
                    icon={<NotebookPen />}
                    title="No notes yet"
                    description={canEdit
                        ? 'Write down their favourite maps, key players and habits for the whole team to read.'
                        : 'The Owner, Captain, Officers and Coaches can write them.'}
                    action={canEdit && <Button variant="secondary" onClick={() => setEditing(opponent)}>Write notes</Button>}
                />
            )}
        </Card>
    );
}

interface NotesFormProps {
    teamId: number;
    opponent: Opponent;
    onCancel: () => void;
    onSaved: () => void;
    onStale: () => void;
}

function NotesForm({ teamId, opponent, onCancel, onSaved, onStale }: NotesFormProps) {
    const [notes, setNotes] = useState(opponent.notes ?? '');
    const save = useAction();

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        const request: UpdateOpponentRequest = { name: opponent.name, notes: notes.trim() || null, version: opponent.version };
        const result = await save.run(() => api.put(`/Opponents/${teamId}/${opponent.id}`, request), 'Failed to save the notes.');
        if (result.ok) onSaved();
        // The text stays in the field, so it can be copied before starting again from the newer notes.
        else if (result.httpStatus === 409) onStale();
    };

    return (
        <form onSubmit={handleSubmit} className="flex flex-col gap-4 px-5 pb-5">
            {save.error && <Alert tone="danger">{save.error}</Alert>}
            <Field label="Scouting notes" hideLabel hint={`${notes.length.toLocaleString('en-US')} of ${MAX_NOTES_LENGTH.toLocaleString('en-US')} characters`}>
                <Textarea
                    value={notes}
                    onChange={e => setNotes(e.target.value)}
                    rows={9}
                    maxLength={MAX_NOTES_LENGTH}
                    placeholder={'Favourite maps and bans\nKey players and their positions\nHabits on T and CT side'}
                    autoFocus
                />
            </Field>
            <div className="flex justify-end gap-2">
                <Button variant="ghost" onClick={onCancel} disabled={save.isRunning}>Cancel</Button>
                <Button type="submit" loading={save.isRunning} loadingText="Saving...">Save notes</Button>
            </div>
        </form>
    );
}
