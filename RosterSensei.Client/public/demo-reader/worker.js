// Reads one demo off the page's thread. The page ends this worker when it's done, which frees
// all the memory the reader used.
//
// The demo is unpacked here (the browser's own gzip and deflate are much faster than doing it in
// WebAssembly), hashed for its fingerprint, and streamed into the Go reader, which keeps only the start
// of the demo and its last full snapshot. Reading the whole demo is the fallback for the rare demo where
// that isn't enough.
importScripts('wasm_exec.js', 'sha256.umd.min.js');

let ready;

function load(version) {
    if (!ready) {
        const go = new Go();
        const url = `demo-reader.wasm?v=${encodeURIComponent(version)}`;
        ready = WebAssembly.instantiateStreaming(fetch(url), go.importObject)
            // Some hosts serve .wasm without its content type, which instantiateStreaming refuses.
            .catch(() => fetch(url).then(response => response.arrayBuffer()).then(bytes => WebAssembly.instantiate(bytes, go.importObject)))
            .then(result => { go.run(result.instance); });
    }
    return ready;
}

function startsWith(bytes, text) {
    return bytes.length >= text.length && [...text].every((c, i) => bytes[i] === c.charCodeAt(0));
}

// Passes the packed bytes through while counting them, for the progress bar.
function counted(stream, total, onProgress) {
    let read = 0;
    return stream.pipeThrough(new TransformStream({
        transform(chunk, controller) {
            read += chunk.byteLength;
            onProgress(total > 0 ? read / total : 1);
            controller.enqueue(chunk);
        },
    }));
}

// The unpacked demo as a stream: plain, .gz, .bz2 or .zip.
async function openDemo(file, onProgress) {
    const magic = new Uint8Array(await file.slice(0, 8).arrayBuffer());
    if (startsWith(magic, 'PBDEMS2')) {
        return counted(file.stream(), file.size, onProgress);
    }
    if (magic[0] === 0x1f && magic[1] === 0x8b) {
        return counted(file.stream(), file.size, onProgress).pipeThrough(new DecompressionStream('gzip'));
    }
    if (startsWith(magic, 'BZh')) {
        const reader = self.bzip2Reader(file, onProgress);
        return new ReadableStream({
            async pull(controller) {
                const chunk = await reader.read();
                if (chunk) controller.enqueue(chunk);
                else controller.close();
            },
        });
    }
    if (startsWith(magic, 'PK\x03\x04')) {
        const entry = await self.zipDemoEntry(file);
        const packed = counted(file.slice(entry.offset, entry.offset + entry.size).stream(), entry.size, onProgress);
        return entry.method === 8 ? packed.pipeThrough(new DecompressionStream('deflate-raw')) : packed;
    }
    if (startsWith(magic, 'HL2DEMO')) {
        throw new Error('this is a CS:GO demo; only CS2 demos can be imported');
    }
    throw new Error("this isn't a CS2 demo (.dem), or a .gz, .bz2 or .zip holding one");
}

// Streams the demo into a reader, and into hasher when one is given.
async function streamInto(file, whole, hasher, onProgress) {
    const demoReader = self.newDemoReader(whole);
    const chunks = (await openDemo(file, onProgress)).getReader();
    try {
        for (;;) {
            const { done, value } = await chunks.read();
            if (done) break;
            hasher?.update(value);
            await demoReader.write(value);
        }
    } finally {
        chunks.releaseLock();
    }
    return demoReader;
}

self.onmessage = async ({ data }) => {
    let reported = 0;
    const onProgress = progress => {
        // At most a hundred updates, however many pieces the file is read in.
        if (progress - reported >= 0.01 || progress === 1) {
            reported = progress;
            self.postMessage({ type: 'progress', value: progress });
        }
    };

    try {
        await load(data.version);
        let fingerprint = null;
        let json;
        try {
            const hasher = await hashwasm.createSHA256();
            const demoReader = await streamInto(data.file, false, hasher, onProgress);
            fingerprint = hasher.digest('hex');
            json = await demoReader.finish(fingerprint);
        } catch (error) {
            if (!error?.needsWhole) throw error;
            // The second pass starts the progress bar over. The fingerprint is only computed again when
            // the first pass stopped before the end of the file.
            reported = 0;
            self.postMessage({ type: 'progress', value: 0 });
            const hasher = fingerprint ? null : await hashwasm.createSHA256();
            const demoReader = await streamInto(data.file, true, hasher, onProgress);
            json = await demoReader.finish(fingerprint ?? hasher.digest('hex'));
        }
        self.postMessage({ type: 'done', summary: JSON.parse(json) });
    } catch (error) {
        self.postMessage({ type: 'failed', message: String(error?.message ?? error), patchVersion: error?.patchVersion || null });
    }
};
