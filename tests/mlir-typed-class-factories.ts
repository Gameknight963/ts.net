export {};

let calls = 0;
function next(): number { return ++calls; }

function make(initial: number, title: string, enabled: boolean) {
    return class Entry {
        value = initial;
        name = title;
        active = enabled;
        read(): number { return this.value; }
    };
}

function beforeFirst(): number {
    let value = 0;
    try { value = new First().read(); }
    catch { value = 1; }
    return value;
}

const First = make(beforeFirst() + next(), "first", true);
const Second = make(next() + 10, "second", false);
const source: number[] = [];
const Missing = make(source[0], "missing", true);

const b = new Second();
const a = new First();
console.log(b.read(), a.read(), calls);
console.log(b.name, a.name);
console.log(b.active);
console.log(a.active);
console.log(new Missing().read());

const data: InstanceType<typeof First>[] = [];
data.push(new First(), new Second());
export function entries(): InstanceType<typeof First>[] { return data; }
console.log(entries()[0]!.read(), entries()[1]!.read());
try { entries()[4]!.read(); }
catch { console.log("missing entry"); }
