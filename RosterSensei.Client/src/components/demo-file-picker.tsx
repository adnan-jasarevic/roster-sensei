import { useRef, useState, type ChangeEvent, type DragEvent } from 'react';
import { FileUp } from 'lucide-react';
import { cx } from '../lib/cx';
import { DEMO_FILE_TYPES } from '../lib/demo-reader';
import { Button, type ButtonProps } from './ui';

interface DemoFileButtonProps extends Omit<ButtonProps, 'onClick' | 'leftIcon'> {
    onFile: (file: File) => void;
    /** Names the hidden file input. */
    inputLabel?: string;
}

/** A button that opens the file picker for one demo. */
export function DemoFileButton({ onFile, inputLabel = 'Demo file', children, ...props }: DemoFileButtonProps) {
    const input = useRef<HTMLInputElement>(null);
    const handleChange = (event: ChangeEvent<HTMLInputElement>) => {
        const file = event.target.files?.[0];
        event.target.value = ''; // So picking the same file again still counts as a change.
        if (file) onFile(file);
    };
    return (
        <>
            <input ref={input} type="file" accept={DEMO_FILE_TYPES} hidden aria-label={inputLabel} onChange={handleChange} />
            <Button {...props} onClick={() => input.current?.click()} leftIcon={<FileUp className="size-4" aria-hidden="true" />}>{children}</Button>
        </>
    );
}

/** Where a demo is dropped or chosen. */
export function DemoDropZone({ onFile }: { onFile: (file: File) => void }) {
    const [isOver, setIsOver] = useState(false);

    const handleDrag = (event: DragEvent) => {
        event.preventDefault(); // Without this the browser opens the dropped file instead.
        setIsOver(true);
    };
    const handleDrop = (event: DragEvent) => {
        event.preventDefault();
        setIsOver(false);
        const file = event.dataTransfer.files[0];
        if (file) onFile(file);
    };

    return (
        <div
            onDragEnter={handleDrag}
            onDragOver={handleDrag}
            onDragLeave={() => setIsOver(false)}
            onDrop={handleDrop}
            className={cx(
                'flex flex-col items-center gap-3 rounded-lg border border-dashed px-5 py-7 text-center transition-colors duration-150',
                isOver ? 'border-accent bg-accent-soft' : 'border-line-strong bg-sunken',
            )}
        >
            <div className="flex flex-col gap-1">
                <h3 className="font-bold text-fg">Import the demo</h3>
                <p className="max-w-[44ch] text-sm text-fg-muted">
                    Fills in the score, map, players and stats. It's read on this device and never uploaded.
                </p>
            </div>
            {/* data-autofocus for when the dialog opens, autoFocus for coming back to this step. */}
            <DemoFileButton onFile={onFile} data-autofocus autoFocus>Choose demo file</DemoFileButton>
            <p className="text-xs text-fg-subtle">Or drop one map's .dem, .gz, .bz2 or .zip here, up to 1 GB.</p>
        </div>
    );
}

export function DemoReadingProgress({ fileName, progress }: { fileName: string; progress: number }) {
    return (
        <div className="flex flex-col gap-2">
            <p role="status" className="text-sm text-fg">Reading <span className="font-semibold break-all">{fileName}</span>...</p>
            <progress className="h-2 w-full accent-(--rs-accent)" max={1} value={progress} aria-label="Reading the demo" />
            <p className="text-xs text-fg-subtle tabular-nums">{Math.round(progress * 100)}%. A big demo can take a minute.</p>
        </div>
    );
}
