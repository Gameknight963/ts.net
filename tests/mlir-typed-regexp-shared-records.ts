export {};

type GetRegex = (index: number) => RegExp;

function cache(prefix: string): GetRegex {
    const entries: RegExp[] = [];
    return (index: number): RegExp => {
        let regex = entries[index];
        if (!regex) {
            regex = new RegExp(prefix + index, "g");
            entries[index] = regex;
        }
        return regex;
    };
}

function announce(label: string, value: number): number {
    console.log(label);
    return value;
}

function getBeforeInitialization(): RegExp {
    const borrowed = { other, side: announce("too early", 0) };
    return borrowed.other.heading(1);
}

try { getBeforeInitialization(); } catch { console.log("uninitialized"); }
const other = { heading: cache("^h"), literal: new RegExp("^x", "g") };
const outer = { group: { other } };
const group = outer.group;
const rules = {
    before: announce("before", 1),
    other: group.other,
    marker: new RegExp("^m"),
    after: announce("after", 2),
};
const heading = rules.other.heading(1);
console.log(heading.test("h1"), other.heading(1).lastIndex, rules.marker.test("m"));
console.log(group.other.literal.test("x"), rules.other.literal.lastIndex);

function localRules(): boolean {
    const local = { heading: cache("^l") };
    const pair = { first: local, second: local };
    const regex = pair.first.heading(2);
    return regex.test("l2") && pair.second.heading(2).lastIndex === 2;
}
console.log(localRules());
