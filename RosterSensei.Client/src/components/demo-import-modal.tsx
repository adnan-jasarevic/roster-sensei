import { useCallback, useState } from 'react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useDemoFile } from '../hooks/use-demo-file';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import {
    addCoaches,
    coachesRequest,
    demoCoaches,
    linkedCount,
    mapScore,
    playersRequest,
    removeCoaches,
    savedCoaches,
    startDemoMap,
    type CoachPick,
    type DemoMap,
} from '../lib/demo-map';
import type { ApplyDemoImportRequest, Match, Team, TeamMember } from '../types';
import { DemoCoaches, DemoMapCheck, DemoScoreLine } from './demo-check';
import { DemoDropZone, DemoFileButton, DemoReadingProgress } from './demo-file-picker';
import { Alert, Button, Field, Modal, Select } from './ui';

interface DemoImportModalProps {
    team: Team;
    match: Match;
    onClose: () => void;
    /** Called with the match as the API saved it. */
    onSaved: (match: Match) => void;
    /** The match changed or is gone: the list should refresh. */
    onStale: () => void;
}

/** Imports one demo into a match that's already there. New matches get theirs in AddMatchModal. */
export default function DemoImportModal({ team, match, onClose, onSaved, onStale }: DemoImportModalProps) {
    const loadMembers = useCallback<ResourceLoader<TeamMember[]>>(
        signal => api.get<TeamMember[]>(`/Teams/${team.id}/members`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: members = [] } = useResource(loadMembers, 'Failed to load the roster.');

    const file = useDemoFile(`/DemoImport/${team.id}/${match.id}/preview`, onStale);
    const [map, setMap] = useState<DemoMap>();
    const [mapOrder, setMapOrder] = useState(1);
    const [coaches, setCoaches] = useState<CoachPick[]>([]);
    const [fixing, setFixing] = useState(false);
    const save = useAction();
    const isSaving = save.isRunning;

    const handleFile = async (picked: File) => {
        save.reset();
        const read = await file.read(picked);
        if (!read) return;
        const next = startDemoMap(read);
        setMap(next);
        setMapOrder(read.preview.mapOrder);
        setCoaches(addCoaches(savedCoaches(match), demoCoaches(next)));
        setFixing(linkedCount(next) === 0);
    };

    const handleChange = (next: DemoMap) => {
        if (map && next.ourSide !== map.ourSide) setCoaches(addCoaches(removeCoaches(coaches, demoCoaches(map), savedCoaches(match)), demoCoaches(next)));
        setMap(next);
    };

    const handleImport = async () => {
        if (!map) return;
        const body: ApplyDemoImportRequest = {
            demo: map.demo,
            ourSide: map.ourSide,
            mapOrder,
            players: playersRequest(map),
            coaches: coachesRequest(coaches),
            version: match.version,
        };
        const result = await save.run(() => api.post<Match>(`/DemoImport/${team.id}/${match.id}`, body), 'Failed to import the demo.');
        if (result.ok) {
            onSaved(result.data.data);
            return;
        }
        if (result.httpStatus === 404 || result.httpStatus === 409) onStale();
    };

    const maxMaps = match.bestOf ?? Math.max(1, match.maps.length);
    const mapOptions = [
        ...match.maps.map((m, index) => ({ value: index + 1, label: `Map ${index + 1}: ${m.mapName}` })),
        ...(match.maps.length < maxMaps ? [{ value: match.maps.length + 1, label: `Add as map ${match.maps.length + 1}` }] : []),
    ];
    const review = file.reading ? undefined : map;

    return (
        <Modal
            open
            onClose={file.reading ? file.cancel : onClose}
            title={`Import demo vs ${match.opponentName}`}
            description={review ? `Does this look right? Read from ${review.fileName}.` : undefined}
            size={review ? 'lg' : 'md'}
            busy={isSaving}
            closeOnBackdrop={false}
            footer={review ? (
                <>
                    <Button className="max-sm:grow" variant="secondary" onClick={() => setFixing(!fixing)} disabled={isSaving}>{fixing ? 'Done fixing' : "Something's wrong"}</Button>
                    <Button className="max-sm:grow" onClick={handleImport} loading={isSaving} loadingText="Importing..." disabled={linkedCount(review) === 0}>Looks right, import stats</Button>
                </>
            ) : (
                <Button variant="ghost" onClick={file.reading ? file.cancel : onClose}>Cancel</Button>
            )}
        >
            <div className="flex flex-col gap-5">
                {file.error && <Alert tone="danger">{file.error}</Alert>}
                {save.error && <Alert tone="danger">{save.error}</Alert>}

                {file.reading && <DemoReadingProgress {...file.reading} />}
                {!file.reading && !map && <DemoDropZone onFile={handleFile} />}

                {review && (
                    <>
                        <DemoScoreLine teamName={team.name} {...mapScore(review)} opponent={match.opponentName} />
                        {(mapOptions.length > 1 || review.preview.replacesImport) && (
                            <Field label="Map of this match" hint={review.preview.replacesImport && mapOrder === review.preview.mapOrder ? 'This map already has demo stats; they will be replaced.' : undefined}>
                                <Select value={mapOrder} options={mapOptions} onChange={setMapOrder} />
                            </Field>
                        )}
                        <DemoMapCheck map={review} members={members} fixing={fixing} onChange={handleChange} />
                        <p className="text-xs text-fg-subtle">These stats replace any typed in by hand. Ratings stay.</p>
                        <DemoCoaches coaches={coaches} members={members} fixing={fixing} onChange={setCoaches} />
                        {fixing && <div><DemoFileButton variant="secondary" onFile={handleFile}>Choose another demo</DemoFileButton></div>}
                    </>
                )}
            </div>
        </Modal>
    );
}
