// After a deploy, a tab still running the old build asks for page files (e.g. statistics-B6K8voOh.js) that the
// new build has replaced. The host answers with index.html, the import fails and the page breaks.
// Vite reports that as vite:preloadError: reload once to pick up the new build instead of showing the error.
// The timestamp stops a reload loop if the file is missing for some other reason.
const lastReloadKey = 'rs-stale-build-reload';
const minSecondsBetweenReloads = 10;

export function reloadOnStaleBuild() {
    window.addEventListener('vite:preloadError', (event) => {
        try {
            const last = Number(sessionStorage.getItem(lastReloadKey)) || 0;
            if (Date.now() - last < minSecondsBetweenReloads * 1000) return;
            sessionStorage.setItem(lastReloadKey, String(Date.now()));
        } catch {
            // Storage is blocked, so a loop can't be ruled out: let the error show as before.
            return;
        }
        event.preventDefault();
        window.location.reload();
    });
}
