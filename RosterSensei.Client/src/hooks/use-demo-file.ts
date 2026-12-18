import { useCallback, useEffect, useRef, useState } from 'react';
import axios from 'axios';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { readDemo } from '../lib/demo-reader';
import type { DemoFile } from '../lib/demo-map';
import type { DemoImportPreview, DemoImportStatus, DemoSummary } from '../types';

type ReaderState =
    | { status: 'idle' }
    | { status: 'reading'; fileName: string; progress: number }
    | { status: 'failed'; error: string };

/**
 * Reads a picked demo on this device and asks the server who is in it: idle, reading or failed.
 * `read` resolves with nothing when it failed or was cancelled. Only the scoreboard is sent.
 */
export function useDemoFile(previewUrl: string, onNotFound?: () => void) {
    const [state, setState] = useState<ReaderState>({ status: 'idle' });
    const reading = useRef<AbortController | null>(null);

    // Stops a demo that is still being read when the dialog closes, so its worker and memory go too.
    useEffect(() => () => reading.current?.abort(), []);

    const fail = useCallback((error: string) => setState({ status: 'failed', error }), []);

    const cancel = useCallback(() => {
        reading.current?.abort();
        setState({ status: 'idle' });
    }, []);

    const read = async (file: File): Promise<DemoFile | undefined> => {
        reading.current?.abort();
        const controller = new AbortController();
        const { signal } = controller;
        reading.current = controller;
        setState({ status: 'reading', fileName: file.name, progress: 0 });

        try {
            const { data } = await api.get<DemoImportStatus>('/DemoImport/status', { signal });
            if (data.paused) {
                fail(data.message ?? 'Demo import is paused right now.');
                return undefined;
            }
        } catch {
            if (!signal.aborted) fail("Couldn't reach the server. Try again in a moment.");
            return undefined;
        }

        let demo: DemoSummary;
        try {
            demo = await readDemo(file, progress => setState(s => (s.status === 'reading' ? { ...s, progress } : s)), signal);
        } catch (failure) {
            const message = failure instanceof Error ? failure.message : String(failure);
            if (!signal.aborted) fail(`Couldn't read this demo: ${message}. If CS2 was just updated, the demo reader may need an update first. You can still enter stats by hand.`);
            return undefined;
        }

        try {
            const { data: preview } = await api.post<DemoImportPreview>(previewUrl, { demo }, { signal });
            if (signal.aborted) return undefined;
            setState({ status: 'idle' });
            return { fileName: file.name, savedAt: new Date(Math.min(file.lastModified, Date.now())), demo, preview };
        } catch (failure) {
            if (signal.aborted) return undefined;
            fail(getApiErrorMessage(failure, 'The server refused this demo.'));
            if (axios.isAxiosError(failure) && failure.response?.status === 404) onNotFound?.();
            return undefined;
        }
    };

    return {
        reading: state.status === 'reading' ? state : undefined,
        error: state.status === 'failed' ? state.error : undefined,
        read,
        cancel,
        fail,
    };
}
