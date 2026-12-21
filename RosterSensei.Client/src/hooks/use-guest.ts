import { useSyncExternalStore } from 'react';
import { isGuest, subscribeGuest } from '../services/session';

/** True while the app runs in guest mode; re-renders when it starts or ends. */
export const useIsGuest = () => useSyncExternalStore(subscribeGuest, isGuest);
