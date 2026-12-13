export {};

function match(pattern: RegExp, text: string): boolean {
    return pattern.test(text);
}

const globalPattern = /a/g;
const alias = globalPattern;
console.log(match(globalPattern, "baab"));
console.log(alias.lastIndex);
console.log(match(alias, "baab"));
console.log(globalPattern.lastIndex);
console.log(match(globalPattern, "baab"));
console.log(alias.lastIndex);

const sticky = /a/y;
sticky.lastIndex = 1.9;
console.log(match(sticky, "ba"));
console.log(sticky.lastIndex);
sticky.lastIndex = 1;
console.log(match(sticky, "ab"));
console.log(sticky.lastIndex);

const plain = new RegExp("a");
plain.lastIndex = 17;
console.log(match(plain, "a"));
console.log(plain.lastIndex);

const anotherPlain = /a/;
anotherPlain.lastIndex = 23;
console.log(/a/.test("a"), /a/.test("x"), plain.lastIndex, anotherPlain.lastIndex);
const firstPlainMatch = /(a|b)/.exec("a")!;
const secondPlainMatch = /(a|b)/.exec("b")!;
console.log(firstPlainMatch[1], secondPlainMatch[1]);

function observedArgument(): string {
    console.log("regex argument evaluated");
    return "a";
}
try {
    new RegExp("(").test(observedArgument());
} catch {
    console.log("invalid regex before argument");
}

const repeated = /(?:(a)|(b))+c/;
repeated.lastIndex = 4;
console.log(match(repeated, "abc"), match(repeated, "ab"), match(repeated, "ac"));
const captures = repeated.exec("abc")!;
console.log(captures[1], captures[2], repeated.lastIndex);
console.log("abc".replace(repeated, "[$1,$2]"));

const backreference = /^(a)\1$/;
console.log(match(backreference, "aa"), match(backreference, "a"));
const folded = /[s]/iu;
console.log(match(folded, "\u017f"), match(folded, "x"));

const unicode = /./uy;
unicode.lastIndex = 1;
console.log(match(unicode, "😀"));
console.log(unicode.lastIndex);
const escaping = new RegExp("/\n");
console.log(escaping.source);
console.log(new RegExp("").source);

function replaceIndent(text: string, indent: number): string {
    const expanded = " ".repeat(indent);
    return text.replace(/^[ \t]+/, match => match.length > 1 ? expanded : " ");
}
console.log(replaceIndent(" \titem", 4), replaceIndent("item", 0));
console.log("\u017f".replace(/[s]/iu, match => "[" + match + "]"));
console.log("\ud83d\ude00".replace(/(?:)/gu, match => "$&" + match));

const replaceGlobal = /a/g;
function nestedReplacement(): string {
    return "a".replace(replaceGlobal, match => match + "!");
}
replaceGlobal.lastIndex = 10;
console.log("aa".replace(replaceGlobal, match => {
    console.log("callback index", replaceGlobal.lastIndex);
    const nested = nestedReplacement();
    replaceGlobal.lastIndex = 4;
    return match + nested;
}), replaceGlobal.lastIndex);

const replaceSticky = /a/y;
replaceSticky.lastIndex = 1;
console.log("ba".replace(replaceSticky, match => {
    console.log("sticky index", replaceSticky.lastIndex);
    replaceSticky.lastIndex = 9;
    return "[" + match + "]";
}), replaceSticky.lastIndex);
console.log("ba".replace(replaceSticky, match => "[" + match + "]"), replaceSticky.lastIndex);

function ignored(): number { console.log("extra argument"); return 0; }
try {
    "a".replace(replaceGlobal, (match: string): string => {
        if (match.length > 0) {
            replaceGlobal.lastIndex = 5;
            throw new Error("stop replacing");
        }
        return match;
    },
    // @ts-expect-error Extra arguments are evaluated before matching.
    ignored());
} catch {
    console.log("callback threw", replaceGlobal.lastIndex);
}

const whitespace = { spaces: / +/g, tabsAndSpaces: /[ \t]+/g };
function collapseWhitespace(text: string, pedantic: boolean): string {
    const spaces = pedantic ? whitespace.spaces : whitespace.tabsAndSpaces;
    return text.replace(spaces, " ");
}
console.log("[" + collapseWhitespace("a \t b", true) + "]", "[" + collapseWhitespace("a \t b", false) + "]");

function chooseRegExp(pedantic: boolean): boolean {
    console.log("choose", pedantic);
    return pedantic;
}
function observedRegExp(label: string, regex: RegExp): RegExp {
    console.log(label);
    return regex;
}
function setPosition(pedantic: boolean): number {
    const selected = chooseRegExp(pedantic)
        ? observedRegExp("spaces", whitespace.spaces)
        : observedRegExp("tabs and spaces", whitespace.tabsAndSpaces);
    selected.lastIndex = pedantic ? 3 : 5;
    return selected.lastIndex;
}
setPosition(true);
setPosition(false);
console.log(whitespace.spaces.lastIndex, whitespace.tabsAndSpaces.lastIndex);

function showSplit(text: string, separator: RegExp, limit?: number): void {
    const parts = text.split(separator, limit);
    console.log(parts.length, parts[0], parts[1], parts[2], parts[3]);
}

showSplit("\na\n\n", /\n/);
showSplit("", /\n/);
showSplit("abc", /\n/);
showSplit("\na\n\n", /\n/, 0);
showSplit("\na\n\n", /\n/, 1);
showSplit("\na\n\n", /\n/, -1);
showSplit("\na\n\n", /\n/, 4294967296);
showSplit("\na\n\n", /\n/, 4294967297);
showSplit("aaaaa", /aa/);
showSplit("a|b||", /\|/);
showSplit("a\\b\\\\", /\\/);

const splitStateful = /\n/gy;
splitStateful.lastIndex = 3;
showSplit("a\nb\n", splitStateful);
console.log(splitStateful.lastIndex);

showSplit("aAb", /a/i);
showSplit("a\r\nb\r", /\r\n|\r/);
showSplit("abxab", /ab|a/);
showSplit("a1b2", /(\d)/);
showSplit("ab", /(?=b)/);
showSplit("\ud83d\ude00", /(?:)/u);
