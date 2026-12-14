export {};

function logInput(text: string): string {
    console.log("input");
    return text;
}

function index(): number {
    console.log("index");
    return 2;
}

function capture(text: string, enabled: boolean): void {
    const left = enabled ? /^(\S+)\s+(.+)$/.exec(logInput(text)) : null;
    const right = enabled ? null : /^(\S+)\s+(.+)$/.exec(logInput(text));
    console.log(left === null, right === null);
    console.log(left?.[index()] ?? "none", right?.[index()] ?? "none");
}

capture("1 apples", false);
capture("2 pears", true);
capture("bad", true);

function indent(line: string, nested: boolean): number {
    const item = nested ? /^(\S+)([ \t][^\n]*)?/.exec(line) : null;
    if (item?.[2]) {
        const markerWidth = item[1].length;
        const content = item[2].replace(/^[ \t]+/, whitespace => " ".repeat(whitespace.length * markerWidth));
        return content.search(/\S/);
    }
    return -1;
}

console.log(indent("- \titem", true), indent("123. item", true), indent("- item", false), indent("-", true));
