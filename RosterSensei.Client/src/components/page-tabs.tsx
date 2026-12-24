import { NavLink } from 'react-router-dom';
import { cx } from '../lib/cx';

export interface PageTabsProps {
    /** Names the tabs for screen readers. */
    label: string;
    tabs: readonly { to: string; label: string }[];
}

/** Links between the pages that share one place in the main navigation. */
export default function PageTabs({ label, tabs }: PageTabsProps) {
    return (
        <nav aria-label={label} className="mb-5 flex gap-6 border-b border-line">
            {tabs.map(tab => (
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
