export {};

const other = { caret: /(^|[^\[])\^/g };

function edit(regex: string | RegExp, flags: string = "") {
    let source: string = typeof regex === "string" ? regex : regex.source;
    const editor = {
        replace: (name: string | RegExp, value: string | RegExp) => {
            let valueSource: string = typeof value === "string" ? value : value.source;
            valueSource = valueSource.replace(other.caret, "$1");
            source = source.replace(name, valueSource);
            return editor;
        },
        getRegex: (): RegExp => new RegExp(source, flags),
    };
    return editor;
}

const token = /NAME/g;
token.lastIndex = 8;
const first = edit(/^NAME/, "i").replace(token, /^title/).getRegex();
const second = edit("^NAME").replace("NAME", "title").getRegex();
console.log(first.test("TITLE"), second.test("TITLE"), second.test("title"), token.lastIndex);

function observe(label: string, value: string): string {
    console.log(label);
    return value;
}
function change(text: string, name: string | RegExp, replacement: string): string {
    // @ts-expect-error The ignored argument is still evaluated.
    return text.replace(name, observe("replacement", replacement), observe("extra", "ignored"));
}
console.log(change("hello", "", "!"));
console.log(change("hello", /z/g, "!"));

const supportsLookbehind = ((suffix = "") => {
    try {
        return !!new RegExp("(?<=a)b" + suffix);
    } catch {
        return false;
    }
})();
const invalidPattern = ((prefix = "") => {
    try {
        return !!new RegExp(prefix + "[");
    } catch {
        return false;
    }
})();
const appendedFlags = ((suffix = "g") => new RegExp("a", "i" + suffix).test("A"))();
console.log(supportsLookbehind, invalidPattern, appendedFlags);

function readCapturedTag(): string { return capturedTag; }

function describePattern(pattern: string | RegExp): string {
    return typeof pattern === "string" ? pattern : pattern.source;
}

try { console.log(readCapturedTag()); }
catch { console.log("tag uninitialized"); }
const capturedTag = "one|" + ("two" + "|three");
console.log(readCapturedTag(), describePattern(capturedTag), describePattern(/fallback/));

function chooseTag(): boolean { return false; }
function tagFromArray(): string {
    const tags: string[] = ["one"];
    return tags[2];
}
const maybeTag = chooseTag() ? "one" + "two" : tagFromArray();
function readMaybeTag(): string { return maybeTag; }
console.log(readMaybeTag() === undefined);
