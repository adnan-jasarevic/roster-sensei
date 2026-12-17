import { type ChangelogEntry } from '../lib/changelog';

/** The grouped list of changes of one release. Used by the Changelog page and the "What's new" popup. */
export default function ReleaseNotes({ entry, headingLevel = 'h3' }: { entry: ChangelogEntry; headingLevel?: 'h3' | 'h4' }) {
    const Heading = headingLevel;
    return (
        <div className="flex flex-col gap-5">
            {entry.groups.map(group => (
                <section key={group.title} className="flex flex-col gap-2">
                    <Heading className="text-xs font-semibold tracking-wide text-fg-subtle uppercase">{group.title}</Heading>
                    <ul className="flex list-disc flex-col gap-1.5 pl-5 text-sm leading-relaxed text-fg-muted marker:text-accent">
                        {group.items.map(item => <li key={item}>{item}</li>)}
                    </ul>
                </section>
            ))}
        </div>
    );
}
