/** Suggests opponents the team already has under a name field. Any other name can still be typed. */
export default function OpponentSuggestions({ id, names }: { id: string; names: string[] }) {
    return (
        <datalist id={id}>
            {names.map(name => <option key={name} value={name} />)}
        </datalist>
    );
}
