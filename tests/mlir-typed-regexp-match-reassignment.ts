export {};

function display(cap: RegExpExecArray): string {
    return cap[0];
}

function choice(text: string): string {
    let cap;
    if ((cap = /a/.exec(text)) || (cap = /b/.exec(text))) {
        return display(cap);
    }
    return cap === null ? "null" : "other";
}

function strip(text: string): string {
    let marker;
    while (text.length !== 0 && (marker = /^a/.exec(text))) {
        text = text.slice(marker[0].length);
    }
    return text;
}

function assign(text: string): string {
    let cap;
    cap = /x/.exec(text);
    if (cap) return cap[0];
    cap = /y/.exec(text);
    return cap ? cap[0] : "none";
}

function negated(text: string): string {
    let cap;
    if (!(cap = /a/.exec(text))) return "missing";
    return cap[0];
}

console.log(choice("a"), choice("b"), choice("c"));
console.log(strip("aaab"), strip("b"), strip(""));
console.log(assign("x"), assign("y"), assign("z"), negated("a"), negated("b"));
