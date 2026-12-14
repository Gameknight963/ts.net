export {};

const primary = /a|(?=x)/g;
const secondary = /b/g;

function fallback(text: string): string {
    console.log("second argument", text);
    return text;
}

function scan(text: string): string {
    primary.lastIndex = 0;
    secondary.lastIndex = 1;
    const match = primary.exec(text) || secondary.exec(fallback(text));
    if (!match) return "no match:" + secondary.lastIndex;
    return "[" + match[0] + "]:" + primary.lastIndex + ":" + secondary.lastIndex;
}

function scanNullish(text: string): string {
    primary.lastIndex = 0;
    secondary.lastIndex = 1;
    const first = primary.exec(text);
    const match = first ?? secondary.exec(fallback(text));
    if (match === null) return "no match:" + secondary.lastIndex;
    return "[" + match[0] + "]:" + primary.lastIndex + ":" + secondary.lastIndex;
}

console.log(scan("aa"), scan("x"), scan("bb"), scan("zz"));
console.log(scanNullish("aa"), scanNullish("x"), scanNullish("bb"), scanNullish("zz"));
