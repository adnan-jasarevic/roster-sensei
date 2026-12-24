import { CircleCheck, CircleDashed } from 'lucide-react';
import { STATUS_LABELS } from '../lib/stratbook';
import type { StratStatus } from '../types';
import { Badge } from './ui';

export function StratStatusBadge({ status }: { status: StratStatus }) {
    return status === 'Ready'
        ? <Badge tone="success" icon={<CircleCheck className="size-3.5" aria-hidden="true" />}>{STATUS_LABELS.Ready}</Badge>
        : <Badge tone="warning" icon={<CircleDashed className="size-3.5" aria-hidden="true" />}>{STATUS_LABELS.NotReady}</Badge>;
}
