import { Compass, LogOut, UserPlus } from 'lucide-react';
import { Button } from './ui';

interface GuestBannerProps {
    onTour: () => void;
    onSignUp: () => void;
    onExit: () => void;
}

/** Always on screen in guest mode: says the data is a sample that won't be kept, with the way out. */
export default function GuestBanner({ onTour, onSignUp, onExit }: GuestBannerProps) {
    return (
        <section aria-label="Guest mode" className="flex shrink-0 flex-wrap items-center gap-x-4 gap-y-2 border-b border-line bg-accent-soft px-3 py-2 lg:px-6">
            <p className="min-w-0 flex-1 text-sm text-fg">
                {/* Phones only have room for the name; the buttons say the rest. */}
                <strong className="font-semibold sm:hidden">Guest mode</strong>
                <strong className="font-semibold max-sm:hidden">You're trying Roster Sensei as a guest.</strong>{' '}
                <span className="text-fg-muted max-sm:hidden">This is a sample team. Your changes stay in this tab and are gone when you reload or leave.</span>
            </p>
            <div className="flex shrink-0 items-center gap-1">
                <Button variant="ghost" size="sm" onClick={onTour} leftIcon={<Compass className="size-4" aria-hidden="true" />}>Tour</Button>
                <Button variant="ghost" size="sm" onClick={onExit} leftIcon={<LogOut className="size-4" aria-hidden="true" />}>Exit</Button>
                <Button size="sm" onClick={onSignUp} data-tour="guest-sign-up" leftIcon={<UserPlus className="size-4" aria-hidden="true" />}>Sign up</Button>
            </div>
        </section>
    );
}
