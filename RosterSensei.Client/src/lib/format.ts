export const formatDate = (iso: string) =>
    new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' });

export const formatShortDate = (iso: string) =>
    new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });

export const formatTime = (iso: string) =>
    new Date(iso).toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' });

export const formatDateTime = (iso: string) =>
    new Date(iso).toLocaleString('en-US', {
        month: 'short',
        day: 'numeric',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
    });

/** "Expires in 3 days" style text for an invite. */
export const formatExpiresIn = (iso: string, now = new Date()) => {
    const hours = Math.max(0, (new Date(iso).getTime() - now.getTime()) / 3_600_000);
    if (hours >= 48) return `Expires in ${Math.floor(hours / 24)} days`;
    if (hours >= 1) return `Expires in ${Math.floor(hours)} ${Math.floor(hours) === 1 ? 'hour' : 'hours'}`;
    return 'Expires in less than an hour';
};
