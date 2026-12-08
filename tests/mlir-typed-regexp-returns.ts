export {};

function make(first: boolean, pattern: string, flags: string = ""): RegExp {
    if (first) return new RegExp(pattern, flags);
    return new RegExp("a", "g");
}

function recursive(depth: number): RegExp {
    if (depth > 0) return recursive(depth - 1);
    return /^#/;
}

function indentedHeading(indent: number): RegExp {
    return new RegExp(`^ {0,${indent}}#`);
}

function formatNumber(value: number): string {
    return "[" + value + "]";
}

function edit(pattern: string) {
    let source: string = pattern;
    const editor = {
        replace: (find: string, replacement: string) => {
            source = source.replace(find, replacement);
            return editor;
        },
        getRegex: (): RegExp => new RegExp(source),
    };
    return editor;
}

const rules = { block: { heading: make(true, "^#") } };
console.log(rules.block.heading.exec("# title") !== null);
console.log(recursive(2).test("# title"));
const first = make(false, "unused");
const second = make(false, "unused");
console.log(first.test("aa"), first.test("aa"), second.test("aa"));
console.log(first.lastIndex, second.lastIndex);
console.log(indentedHeading(2).test("  # title"), indentedHeading(1).test("  # title"));
console.log(formatNumber(-0), formatNumber(0 / 0), formatNumber(1 / 0), formatNumber(1e-7));
const numbers: number[] = [7];
console.log(formatNumber(numbers[0]), formatNumber(numbers[2]));

const firstEditor = edit("^name");
const secondEditor = edit("^other");
const alias = firstEditor;
console.log(alias.replace("name", "title").getRegex().test("title"));
console.log(firstEditor.getRegex().test("title"));
console.log(secondEditor.getRegex().test("title"));

const missing: string[] = new Array<string>(1);
console.log(edit(missing[0]).getRegex().source);

try {
    make(true, "[").test("invalid");
} catch {
    console.log("invalid pattern");
}
