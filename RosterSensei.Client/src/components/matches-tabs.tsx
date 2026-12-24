import { OPPONENTS_PATH } from '../lib/opponents';
import PageTabs from './page-tabs';

const TABS = [
    { to: '/matches', label: 'All matches' },
    { to: OPPONENTS_PATH, label: 'Opponents' },
];

/** Switches between the two pages under Matches. */
export default function MatchesTabs() {
    return <PageTabs label="Matches and opponents" tabs={TABS} />;
}
