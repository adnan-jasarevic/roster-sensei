import { NavLink } from 'react-router-dom';
import { cx } from '../lib/cx';
import { OPPONENTS_PATH } from '../lib/opponents';

const TABS = [
    { to: '/matches', label: 'All matches' },
    { to: OPPONENTS_PATH, label: 'Opponents' },
];

/** Switches between the two pages under Matches. */
export default function MatchesTabs() {
    return (
        <nav aria-label="Matches and opponents" className="mb-5 flex gap-6 border-b border-line">
            {TABS.map(tab => (
                <NavLink
                    key={tab.to}
                    to={tab.to}
                    end
                    className={({ isActive }) => cx(
                        '-mb-px flex h-11 items-center border-b-2 text-sm font-semibold transition-colors duration-150',
                        isActive ? 'border-accent text-fg' : 'border-transparent text-fg-muted hover:border-line-strong hover:text-fg',
                    )}
                >
                    {tab.label}
                </NavLink>
            ))}
        </nav>
    );
}
