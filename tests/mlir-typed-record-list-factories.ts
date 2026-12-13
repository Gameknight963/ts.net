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
