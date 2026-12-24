import { useEffect, useState, type ReactNode } from 'react';
import { StratSheetsContext, type StratSheets } from '../hooks/strat-sheets-context';

/**
 * Keeps the stratbook's tables while the user is on other pages, so text that couldn't be saved is still there
 * when they come back. Lives in the signed-in layout: signing out forgets it all.
 */
export default function StratSheetsProvider({ children }: { children: ReactNode }) {
    const [sheets] = useState<StratSheets>(() => new Map());

    useEffect(() => {
        const warn = (event: BeforeUnloadEvent) => {
            if ([...sheets.values()].some(sheet => sheet.hasUnsaved())) event.preventDefault();
        };
        window.addEventListener('beforeunload', warn);
        return () => window.removeEventListener('beforeunload', warn);
    }, [sheets]);

    return <StratSheetsContext.Provider value={sheets}>{children}</StratSheetsContext.Provider>;
}
