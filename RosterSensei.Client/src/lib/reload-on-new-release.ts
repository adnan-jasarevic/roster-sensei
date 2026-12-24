// Every release replaces the site's files, and the old ones are gone. A tab that was open before the release
// still runs the old code, so the first time it opens a page that's loaded on demand (Statistics, Calendar,
// ...) the file it asks for no longer exists and the page would come up blank. Reloading picks up the new
// release instead. At most once a minute, so a file that is really missing can't cause a reload loop: after that the
// error goes on to the page's crash screen.

const LAST_RELOAD_KEY = 'rs-release-reload-at';
const MIN_GAP_MS = 60_000;

let reloadStartedAt = -Infinity;

/** Whether the page is about to be replaced, so there's no point in showing that something failed. */
export const isReloadingForNewRelease = () => performance.now() - reloadStartedAt < 5000;

export function reloadOnNewRelease() {
    window.addEventListener('vite:preloadError', event => {
        try {
            const last = Number(sessionStorage.getItem(LAST_RELOAD_KEY)) || 0;
            if (Date.now() - last < MIN_GAP_MS) return;
            sessionStorage.setItem(LAST_RELOAD_KEY, String(Date.now()));
        } catch {
            // Without storage there's no way to stop a loop, so the error goes through as it is.
            return;
        }
        event.preventDefault();
        reloadStartedAt = performance.now();
        window.location.reload();
    });
}
