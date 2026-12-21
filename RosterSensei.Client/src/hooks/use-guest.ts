import { useState } from 'react';
import { isGuest } from '../services/session';

/**
 * True while the app runs in guest mode. Read once when the component mounts: guest mode only starts on the
 * sign-in page and only ends by leaving the app. Not following the end keeps the parts for signed-in users
 * from mounting, and calling the server, in the moment between leaving guest mode and the page changing.
 */
export const useIsGuest = () => useState(isGuest)[0];
