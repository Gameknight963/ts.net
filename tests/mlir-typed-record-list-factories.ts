export {};

type Entry = { id: number } & { size: number };

function makeEntry(id: number): Entry {
    console.log("make", id);
    if (id < 0) throw new Error("invalid entry");
    if (id === 0) return { id, size: 1 };
    return { id, size: id * 2 };
}

function collect(): void {
    const entries: Entry[] = [];
    const first = makeEntry(0);
    entries.push(first);
    for (let id = 1; id <= 2; id++) entries.push(makeEntry(id));
    first.size = 7;
    for (let i = 0; i < entries.length; i++) {
        const entry = entries[i];
        console.log(entry.id, entry.size);
    }
}

collect();

type Change = { count: number; added: boolean };

class DiffLists {
    private build(): Change[] {
        const components: Change[] = [];
        components.push({ count: 3, added: true });
        components.push({ count: 5, added: false });
        return components;
    }

    private postProcess(components: Change[]): Change[] {
        components.reverse();
        const head = components[0];
        head.count++;
        return components;
    }

    classCall(): number {
        const components = this.build();
        const changes = this.postProcess(components);
        return changes[0].count * 100 + components[1].count;
    }
}

class DiffLocalLists {
    private build(): Change[] {
        const components: Change[] = [];
        components.push({ count: 3, added: true });
        components.push({ count: 5, added: false });
        return components;
    }

    private reverse(components: Change[]): Change[] {
        return components.reverse();
    }

    localCall(): number {
        const finish = (components: Change[]): Change[] => this.reverse(components);
        const changes = finish(this.build());
        return changes[0].count * 100 + changes[1].count;
    }

    copyAndRebind(): number {
        const finish = (components: Change[]): Change[] => {
            components = components.slice();
            components = this.reverse(components);
            return components;
        };
        const original = this.build();
        const changes = finish(original);
        return original[0].count * 100 + changes[0].count;
    }
}

const localLists = new DiffLocalLists();
console.log(new DiffLists().classCall(), localLists.localCall(), localLists.copyAndRebind());

function optionalListIndex(): number {
    console.log("optional list key");
    return 0;
}

class OptionalChangeLists {
    private find(mode: number): Change[] | undefined {
        const changes: Change[] = [];
        if (mode === -1) return undefined;
        if (mode < 0) return;
        if (mode === 0) return changes || (console.log("unexpected list fallback"), true);
        changes.push({ count: 4, added: true });
        if (mode === 1) return changes;
    }

    private forward(mode: number): Change[] | undefined {
        return this.find(mode);
    }

    private read(changes: Change[] | undefined): number {
        return changes && changes.length ? changes[0].count : -1;
    }

    count(mode: number): number {
        const changes = this.forward(mode);
        return changes ? changes.length : -1;
    }

    inspect(mode: number): number {
        return this.read(this.forward(mode));
    }

    index(mode: number): number {
        return (this.forward(mode) as Change[])[optionalListIndex()].count;
    }

    sum(mode: number): number {
        let total = 0;
        for (const change of this.forward(mode) as Change[]) total += change.count;
        return total;
    }
}

const optionalChangeLists = new OptionalChangeLists();
console.log(optionalChangeLists.count(-1), optionalChangeLists.count(-2),
    optionalChangeLists.count(0), optionalChangeLists.count(1), optionalChangeLists.count(2),
    optionalChangeLists.inspect(1), optionalChangeLists.inspect(2));
try { optionalChangeLists.index(2); } catch { console.log("missing optional list"); }
console.log(optionalChangeLists.sum(0), optionalChangeLists.sum(1));
try { optionalChangeLists.sum(2); } catch { console.log("missing iterable"); }
