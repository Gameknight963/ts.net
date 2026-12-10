export {};

function note(): number {
    console.log("before rule lookup");
    return 1;
}

function select(mode: boolean) {
    return mode ? gfm : normal;
}

function make(mode: boolean) {
    const revision = note();
    if (mode) return { selected: select(true), revision };
    return { selected: select(false), revision };
}

function forward(mode: boolean) {
    if (mode) {
        return make(true);
    } else {
        return make(false);
    }
}

try { forward(true); } catch { console.log("uninitialized"); }
const normal = { heading: new RegExp("^n", "g"), shared: { marker: new RegExp("^s", "g") } };
const gfm = { ...normal, heading: new RegExp("^g", "g") };
const first = forward(false);
const second = forward(false);
const alternative = forward(true);
first.selected = gfm;
console.log(first.selected.heading.test("g"), alternative.selected.heading.lastIndex);
console.log(second.selected.heading.test("n"), normal.heading.lastIndex, second.revision);
console.log(second.selected.shared.marker.test("s"), alternative.selected.shared.marker.lastIndex);
const combined = { ...forward(true), marker: new RegExp("^r") };
console.log(combined.selected.heading.lastIndex, combined.marker.test("r"));

class Grammar {
    static get rules() {
        return { heading: /^#/g, revision: 1 };
    }
    static get marker(): RegExp { return /^-/g; }
}

const before = Grammar.rules;
console.log(before.heading.test("# heading"), before.heading.lastIndex, before.revision);
console.log(Grammar.rules.heading.lastIndex);
console.log(Grammar.marker.test("- item"), Grammar.marker.lastIndex);
