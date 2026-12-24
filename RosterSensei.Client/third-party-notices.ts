import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import type { Plugin } from 'vite';

interface Package {
    name: string;
    license: string;
    text: string;
}

function packageOf(file: string): Package | null {
    if (!file.includes('/node_modules/')) return null;
    let dir = dirname(file);
    // Packages can have a nested package.json without a name, only to mark a folder as ESM.
    while (dir.includes('/node_modules/')) {
        const manifest = join(dir, 'package.json');
        if (existsSync(manifest)) {
            const { name, version, license } = JSON.parse(readFileSync(manifest, 'utf8')) as { name?: string; version?: string; license?: unknown };
            if (name && version) {
                const texts = readdirSync(dir).filter(f => /^(licen[cs]e|copying|notice)/i.test(f)).sort();
                return {
                    name,
                    license: typeof license === 'string' ? license : 'see below',
                    text: texts.map(f => readFileSync(join(dir, f), 'utf8').replaceAll('\r', '').trim()).join('\n\n'),
                };
            }
        }
        dir = dirname(dir);
    }
    return null;
}

const INTRO = `Roster Sensei uses the software and fonts below. Each part keeps its own license.
The source code of every npm package is at https://www.npmjs.com/package/<name>.
The licenses of the demo reader are in /demo-reader/licenses.txt.
`;

// Tailwind's CSS is written by its plugin, so it isn't one of the build's modules.
const files = new Set([join(import.meta.dirname, 'node_modules/tailwindcss/package.json')]);

/** For `worker.plugins`: web workers are built apart from the site, before it's done. */
export function workerNotices(): Plugin {
    return {
        name: 'third-party-notices-worker',
        generateBundle() {
            for (const id of this.getModuleIds()) files.add(id);
        },
    };
}

/**
 * Writes the licenses of every package that ends up in the website to third-party-notices.txt. Most licenses
 * ask for this. Made from the build itself, so it stays right when dependencies change.
 */
export function thirdPartyNotices(): Plugin {
    return {
        name: 'third-party-notices',
        apply: 'build',
        generateBundle() {
            for (const id of this.getModuleIds()) files.add(id);
            const packages = new Map<string, Package>();
            for (const file of files) {
                const found = packageOf(file.replace(/^\0/, '').replace(/\?.*$/, ''));
                if (found) packages.set(found.name, found);
            }

            const byText = new Map<string, Package[]>();
            for (const found of [...packages.values()].sort((a, b) => a.name.localeCompare(b.name, 'en'))) {
                if (!found.text) this.error(`${found.name} has no license file. Add its license to third-party-notices.ts.`);
                byText.set(found.text, [...(byText.get(found.text) ?? []), found]);
            }
            const parts = [...byText].map(([text, users]) => `${'='.repeat(80)}\n${users.map(p => `${p.name} (${p.license})`).join('\n')}\n\n${text}\n`);
            this.emitFile({ type: 'asset', fileName: 'third-party-notices.txt', source: [INTRO, ...parts].join('\n') });
        },
    };
}
