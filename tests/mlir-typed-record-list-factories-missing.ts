export {};

type Entry = { id: number } & { size: number };

function makeEntry(id: number): Entry | undefined {
    return id < 0 ? undefined : { id, size: 2 };
}

function collect(): void {
    const entries: (Entry | undefined)[] = [];
    entries.push(makeEntry(-1), makeEntry(1));
    console.log(entries.length, 0 in entries, entries[0] === undefined, entries[1]?.size);
}

collect();

class ObserveEntryList {
    private build(): Entry[] {
        const entries: Entry[] = [];
        entries.push({ id: 1, size: 7 });
        return entries;
    }

    private observe(entries: Entry[]): Entry[] {
        console.log(Object.keys(entries).join(","));
        return entries;
    }

    run(): number {
        const finish = (entries: Entry[]): Entry[] => this.observe(entries);
        return finish(this.build())[0].size;
    }
}

console.log(new ObserveEntryList().run());

class ReassignUnknownList {
    private build(): Entry[] {
        const entries: Entry[] = [];
        entries.push({ id: 1, size: 7 });
        return entries;
    }

    run(): number {
        const finish = (entries: Entry[]): Entry[] => {
            entries = JSON.parse('[{"id":2,"size":12}]');
            return entries;
        };
        return finish(this.build())[0].size;
    }
}

console.log(new ReassignUnknownList().run());

function listOrNull(missing: boolean): Entry[] | null {
    const entries: Entry[] = [];
    entries.push({ id: 1, size: 7 });
    if (missing) return null;
    return entries;
}

const nullListResult = listOrNull(true);
const presentListResult = listOrNull(false);
console.log(nullListResult === null, presentListResult?.[0].size);

function maybeEntries(missing: boolean): Entry[] | undefined {
    const entries: Entry[] = [];
    entries.push({ id: 2, size: 9 });
    if (!missing) return entries;
}

function chooseEntries(missing: boolean): number {
    const selected = maybeEntries(missing) || true;
    return selected === true ? -1 : selected[0].size;
}
console.log(chooseEntries(false), chooseEntries(true));
