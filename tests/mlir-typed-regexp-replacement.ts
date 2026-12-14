export {};

const plain = /(a)?b/i;
plain.lastIndex = 9;
console.log("Aba".replace(plain, "[$1,$&,$<unknown>]"), plain.lastIndex);
console.log("zzz".replace(plain, "unused"), plain.lastIndex);
console.log("b".replace(plain, "[$1,$11,$$]"));

const global = /(?<x>a)|(?<x>b)/gi;
global.lastIndex = 7;
console.log("aBA".replace(global, "[$<x>,$<missing>]"), global.lastIndex);

const sticky = /a/y;
sticky.lastIndex = 1;
console.log("ba".replace(sticky, "!"), sticky.lastIndex);
console.log("ba".replace(sticky, "?"), sticky.lastIndex);

const both = /a/gy;
both.lastIndex = 1;
console.log("ba".replace(both, "?"), both.lastIndex);
console.log("aab".replace(both, "?"), both.lastIndex);

const utf16 = "😀".replace(/(?:)/g, "!");
const codePoint = "😀".replace(/(?:)/gu, "!");
console.log(utf16.length, utf16.charCodeAt(2), codePoint.length, codePoint.charCodeAt(2));

function input(label: string, value: string): string {
    console.log(label);
    return value;
}
function search(label: string): RegExp {
    console.log(label);
    return /a/;
}
console.log(input("receiver", "aba").replace(search("search"), input("replacement", "!")));

function replaceBeforeInitialization(): string {
    return "aba".replace(search("pattern before initialization"), translate);
}

try { console.log(replaceBeforeInitialization()); }
catch { console.log("uninitialized callback"); }

const translate = (letter: string): string => letter === "b" ? "" : "A";
console.log("aba".replace(/a/g, translate), "aba".replace(/b/g, translate));

const offsetPatterns = { fold: /k/giu };
const folded = offsetPatterns.fold;
folded.lastIndex = 99;
console.log("\ud83d\ude00\u212aK".replace(folded, (match: string, offset: number, input: string): string => {
    console.log(match === "\u212a", offset, input.charCodeAt(0), folded.lastIndex);
    folded.lastIndex = offset + 1;
    return "!";
}), folded.lastIndex);

const offsetSticky = /a/y;
offsetSticky.lastIndex = 1;
console.log("ba".replace(offsetSticky, (match, offset) => {
    console.log(offset, offsetSticky.lastIndex);
    return "!";
}), offsetSticky.lastIndex);
console.log("b".replace(offsetSticky, (match, offset) => {
    console.log("unexpected match", offset);
    return "?";
}), offsetSticky.lastIndex);

const reportOffset = (match: string, offset: number): string => match + offset;
console.log("aba".replace(/a/g, reportOffset), "aba".replace(/b/g, reportOffset));

function replaceOptional(text: string, replacement?: string): string {
    if (replacement === undefined) return text;
    return text.replace(/a/g, replacement);
}

function absentReplacement(text: string, replacement?: string): string {
    if (undefined !== replacement) return text.replace(/a/g, replacement);
    return text;
}

console.log(replaceOptional("aba"), replaceOptional("aba", ""), replaceOptional("aba", "x"));
console.log(replaceOptional(input("optional receiver", "aba"), void input("optional replacement", "")));
console.log(absentReplacement("aba"), absentReplacement("ba", undefined));

const pipeRules = { delimiter: /\|/g };
function markUnescapedPipes(row: string): string {
    return row.replace(pipeRules.delimiter, (_match, offset, input) => {
        let index = offset;
        let escaped = false;
        while (--index >= 0 && input[index] === "\\") escaped = !escaped;
        let pastEnd = offset;
        while (++pastEnd < input.length) { }
        console.log(input[pastEnd]);
        return escaped ? "|" : " |";
    });
}

const bytes = new Uint8Array([1, 2]);
console.log(bytes[0], Array.isArray(bytes));
console.log(markUnescapedPipes("|\\|\\\\|"), markUnescapedPipes("\ud83d\ude00|"));

const entityFor = (character: string): string => entities[character];
try { console.log("<".replace(/[<>]/g, entityFor)); }
catch { console.log("uninitialized entity table"); }

const entities: Record<string, string> = {
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;",
};
const entityPatterns = {
    all: /[&<>"']/g,
    raw: /[<>"']|&(?!(#\d{1,7}|#[Xx][a-fA-F0-9]{1,6}|\w+);)/g,
};
console.log("<&> \"a\" 'b' &amp; &#x26; &plain".replace(entityPatterns.all, entityFor));
console.log("<&> \"a\" 'b' &amp; &#x26; &plain".replace(entityPatterns.raw, entityFor));
console.log("unchanged".replace(entityPatterns.raw, entityFor));
