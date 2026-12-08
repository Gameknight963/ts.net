class Entry { label = "old"; }
const entries: Entry[] = [new Entry()];

export function getEntries(): Entry[] { return entries; }
export function append(): number { return entries.push(new Entry()); }
