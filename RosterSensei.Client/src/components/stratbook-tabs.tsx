import PageTabs from './page-tabs';

const TABS = [
    { to: '/stratbook', label: 'All strats' },
    { to: '/stratbook/cheat-sheet', label: 'Cheat sheet' },
];

/** Switches between the whole stratbook and one position's cheat sheet. */
export default function StratbookTabs() {
    return <PageTabs label="Stratbook and cheat sheet" tabs={TABS} />;
}
