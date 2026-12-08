export {};

function observe(label: string, value: string): string {
    console.log(label);
    return value;
}

type Rules = {
    block: {
        heading: RegExp;
        fromText: (pattern: string) => RegExp;
        divider: RegExp;
        replace: (needle: string | RegExp, text: string) => string;
    };
};

function beforeInitialization(): boolean {
    return rules.block.fromText(observe("unreachable argument", "a")).test("a");
}

try { console.log(beforeInitialization()); }
catch { console.log("uninitialized"); }

const rules: Rules = {
    block: {
        heading: new RegExp(observe("heading", "^#")),
        fromText: (pattern: string): RegExp => new RegExp(pattern, "g"),
        divider: new RegExp(observe("divider", "-")),
        replace: (needle: string | RegExp, text: string): string => text.replace(needle, "!"),
    },
};

function check(table: Rules, text: string): boolean {
    return table.block.fromText("title").test(text);
}

const block = rules.block;
console.log(check(rules, "title"));
console.log(block.heading.test("# heading"), block.divider.test("-"));
const first = block.fromText("a");
const second = block.fromText("a");
console.log(first.test("aa"), first.test("aa"), second.test("aa"));
console.log(first.lastIndex, second.lastIndex);
console.log(block.replace("a", "aba"), block.replace(first, "aba"), first.lastIndex);

const factories = { make: (pattern: string): RegExp => new RegExp(pattern) };
console.log(factories.make("^end$").test("end"));
