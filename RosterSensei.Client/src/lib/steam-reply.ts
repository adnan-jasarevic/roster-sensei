/** The openid.* fields Steam added to the URL when it sent the user back, or null when it didn't. */
export function readSteamReply(params: URLSearchParams): Record<string, string> | null {
    if (!params.has('openid.mode')) return null;
    const reply: Record<string, string> = {};
    params.forEach((value, key) => {
        if (key.startsWith('openid.')) reply[key] = value;
    });
    return reply;
}
