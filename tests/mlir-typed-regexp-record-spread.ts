export {};

function note(label: string, value: number): number {
    console.log(label);
    return value;
}

function copyBeforeInitialization(): boolean {
    const rules = {
        before: note("before reading source", 0),
        ...later,
        after: note("after reading source", 0),
    };
    return rules.heading.test("h");
}

try { copyBeforeInitialization(); } catch { console.log("uninitialized"); }
const later = { heading: new RegExp("^h") };

const normal = {
    revision: 2,
    heading: new RegExp("^n", "g"),
    nested: { pattern: new RegExp("^s", "g") },
};
const registry = { normal };
const base: { revision?: number; heading: RegExp; nested: { pattern: RegExp } } = registry.normal;
const revision: { revision?: number } = { revision: 3 };
const gfm = {
    revision: note("initial revision", 1),
    ...base,
    ...revision,
    heading: new RegExp("^g", "g"),
    ...{ other: new RegExp("^o") },
    tail: note("tail", 4),
};
const retained = normal.nested;
normal.nested = { pattern: new RegExp("^x", "g") };
console.log(gfm.revision, gfm.heading.test("g"), normal.heading.lastIndex, gfm.other.test("o"), gfm.tail);
console.log(gfm.nested.pattern.test("s"), retained.pattern.lastIndex, normal.nested.pattern.lastIndex);
