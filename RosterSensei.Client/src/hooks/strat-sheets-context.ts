import { createContext, useContext } from 'react';
import type { StratSheet } from '../lib/strat-sheet';

/** Every team's stratbook table that was opened since signing in, by team id. */
export type StratSheets = Map<number, StratSheet>;

export const StratSheetsContext = createContext<StratSheets | null>(null);

export function useStratSheets() {
    const context = useContext(StratSheetsContext);
    if (!context) throw new Error('useStratSheets must be used inside <StratSheetsProvider>.');
    return context;
}
