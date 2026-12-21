export {};
function append(value: string, suffix: string): string {
    let result = value;
    result += suffix;
    return result;
}
function choose(flag: boolean, left: string, right: string): string {
    let result = left;
    if (flag) result = right;
    return result;
}
function same(a: string, b: string): boolean { return a === b; }
function different(a: string, b: string): boolean { return a !== b; }
function compare(a: string, b: string): number {
    let result = 0;
    if (a < b) result += 1;
    if (a <= b) result += 2;
    if (a > b) result += 4;
    if (a >= b) result += 8;
    return result;
}
function effects(): string {
    let x = "a";
    console.log(x + (x = "b"));
    x = "a";
    x += (x = "b");
    return x;
}
function echo(value: string): string { console.log(value); return value; }
function flags(value: boolean): boolean {
    let flag = value;
    flag = !flag;
    return flag;
}
function boolEqual(a: boolean, b: boolean): boolean { return a === b; }
function boolDifferent(a: boolean, b: boolean): boolean { return a !== b; }
function ternary(flag: boolean): string { return flag ? "yes" : "no"; }
function stringOr(a: string, b: string): string { return a || b; }
function stringAnd(a: string, b: string): string { return a && b; }
function lazyOr(value: string): string { return value || echo("OR RHS"); }
function lazyAnd(value: string): string { return value && echo("AND RHS"); }
function notString(value: string): boolean { return !value; }
function notNumber(value: number): boolean { return !value; }
function numericOr(a: number, b: number): number { return a || b; }
function numericAnd(a: number, b: number): number { return a && b; }
function stringTruthy(value: string): number { if (value) return 1; return 0; }
function loopLocals(count: number): string {
    let result = "";
    for (let i = 0; i < count; i++) {
        let piece = "x";
        if (i > 0) {
            const suffix = "a";
            piece += suffix;
        }
        result += piece;
    }
    return result;
}
console.log(append("hello", " world"));
console.log("null coercion", "a" + null, null + "b");
console.log(choose(true, "left", "right"));
console.log(choose(false, "left", "right"));
console.log(effects());
console.log(flags(true));
console.log(flags(false));
console.log(same("same", append("sa", "me")));
console.log(different("same", "other"));
console.log(compare("a", "b"));
console.log(compare("b", "a"));
console.log(compare("a", "a"));
console.log(compare("\uE000", "\u{10000}"));
console.log(compare("\ud800", "\ufffd"));
console.log(compare("a\0b", "a\0c"));
console.log(same("\ud800", "\ufffd"));
console.log(same(append("\ud800", "\udc00"), "\u{10000}"));
console.log(same("\udc00", "\ufffd"));
console.log(append("\ud800", "x").length);
console.log("😀".length);
console.log("".length);
console.log("a\0b".length);
console.log(same("雪 // \"quote\" \\ slash", append("雪 // ", "\"quote\" \\ slash")));
console.log(append(echo("first"), echo("second")));
let truth = true;
let falsity = false;
console.log(boolEqual(truth, !falsity));
console.log(boolDifferent(truth, falsity));
console.log(truth && flags(false));
console.log(falsity || flags(true));
console.log(ternary(truth));
console.log(ternary(falsity));
console.log(stringOr("", "fallback"));
console.log(stringAnd("kept", "result"));
console.log(lazyOr("kept"));
console.log(lazyAnd(""));
console.log(lazyOr(""));
console.log(lazyAnd("kept"));
console.log(notNumber(0 / 0));
console.log(notNumber(-0));
console.log(notString(""));
console.log(notString("x"));
console.log(numericOr(0 / 0, 7));
console.log(numericAnd(2, 3));
console.log(stringTruthy("text"));
console.log(stringTruthy(""));
console.log(loopLocals(0));
console.log(loopLocals(3));
console.log("value=" + 12.5);
console.log(12.5 + "=value");
console.log("bool=" + true);
console.log(false + "=bool");
console.log("zero=" + -0);
console.log("nan=" + (0 / 0));
console.log("infinity=" + (1 / 0));
console.log("small=" + 1e-7);
console.log("large=" + 1e21);
console.log(`template ${42} ${false} ${"text"}`);
let assigned = "number=";
assigned += 3;
console.log(assigned);
console.log(typeof 1);
console.log(typeof true);
console.log(typeof "text");
console.log(typeof echo("typeof side effect"));
console.log(typeof console.log("void side effect"));
console.log(typeof (assigned = "changed"));
console.log(assigned);
console.log(1 / numericAnd(-0, 3));
console.log(numericAnd(0 / 0, 3));

function range(text: string, start: number, end?: number): string {
    return text.substring(start, end);
}
console.log(range("abcdef", 4, 1), range("abcdef", -2, 3.8), range("abcdef", NaN, 2));
console.log(range("abcdef", Infinity, -Infinity), range("abcdef", 2), range("abcdef", 2, 0));
console.log(same(range("\ud83d\ude00", 0, 1), "\ud83d"), same(range("\ud83d\ude00", 1), "\ude00"));
// @ts-expect-error The extra operand is evaluated even though substring ignores it.
console.log("abcdef".substring(2, void echo("missing end"), void echo("extra bound")));

const missingString: string[] = new Array<string>(1);
try {
    console.log(missingString[0].substring(echo("unreachable bound").length));
} catch {
    console.log("missing range receiver");
}

console.log("\ufeffabc \t".trim() === "abc", "\u0085abc\u0085".trim() === "\u0085abc\u0085");
console.log(" \t".trim().length, " a\ufeff".trimStart().length, "\ufeffa\t".trimEnd().length);
console.log("\u00df".toUpperCase(), "\u1e9e".toLowerCase().toUpperCase());
console.log("\u039f\u03a3\u0301".toLowerCase() === "\u03bf\u03c2\u0301");
console.log("\u0130".toLowerCase() === "i\u0307", "i".toUpperCase() === "I");
// @ts-expect-error Arguments are evaluated even though trim takes none.
console.log(" padded ".trim(void echo("discarded trim argument")));

function compareTrimmed(left: string, right: string, trim: boolean): boolean {
    if (trim) {
        left = left.trim();
        right = right.trim();
    }
    return left === right;
}

console.log(compareTrimmed("\ufeffa\u00a0", " a\t", true), compareTrimmed(" a", "a ", false));
console.log(compareTrimmed("\u0085a ", "a", true), compareTrimmed(" \t", "", true));

function compareAndReturnTrimmed(left: string, right: string): string {
    const trimmed = left.trim();
    return trimmed === right.trim() ? trimmed : "different";
}
console.log(compareAndReturnTrimmed(" hello ", "\thello "), compareAndReturnTrimmed("a ", "b "));
try {
    // @ts-expect-error A missing receiver fails before evaluating the argument.
    console.log(missingString[0].toUpperCase(echo("unreachable casing argument")));
} catch {
    console.log("missing casing receiver");
}

const astral = "\uD83D\uDE00";
console.log(astral.charAt(0).charCodeAt(0), astral.charAt(1.8).charCodeAt(0));
console.log(astral[-0].charCodeAt(0), astral[1].charCodeAt(0), astral[1.8] === undefined);
console.log(astral.codePointAt(0), astral.codePointAt(1.8), astral.codePointAt(2));
console.log(astral.charAt(Infinity) === "", astral[-Infinity] === undefined);
console.log("".charAt(0), "".codePointAt(0), ""[0]);
console.log("ab".charAt(NaN), "ab"[NaN], "ab".codePointAt(-0));
console.log(astral.charCodeAt(-0.9999999999999999), astral.codePointAt(-0.9999999999999999));
console.log(astral.charCodeAt(-1), astral.codePointAt(4294967297));
console.log("".charAt(-0.5), "".charCodeAt(-0.5), "".codePointAt(NaN));

function codeUnitPosition(text: string, start: number, needle: number): number {
    let index = start;
    const length = text.length;
    while (index < length && text.charCodeAt(index) !== needle) index += 1;
    return index;
}

console.log(codeUnitPosition("ab", 0, 98), 1 / codeUnitPosition("ab", -0, 97));
console.log(codeUnitPosition("ab", -0.5, 97), codeUnitPosition("ab", -1.5, 98));
console.log(codeUnitPosition(astral, 0, 0xDE00), codeUnitPosition("a\0", 0, 0));
console.log(codeUnitPosition("ab", 0, NaN), codeUnitPosition("ab", 0, 65536));
console.log(codeUnitPosition("ab", NaN, 98), codeUnitPosition("ab", Infinity, 98), codeUnitPosition("", -0.5, 97));

function countSkipped(text: string, needle: number): number {
    let count = 0;
    let index = 0;
    while (index < text.length && text.charCodeAt(index) !== needle) {
        count += 2;
        index += 1;
    }
    return count;
}

console.log(countSkipped("banana", 110));

function scanAgainstIndex(text: string): number {
    let index = 0;
    while (index < text.length && text.charCodeAt(index) !== index) index += 1;
    return index;
}

console.log(scanAgainstIndex("\u0001\u0001"));

const lineFeed: number = 10;
const carriageReturn: number = 13;

function fieldEnd(text: string, start: number, separator: number): number {
    const first = text.charCodeAt(start);
    if (first === separator || first === lineFeed || first === carriageReturn) return start;
    let index = start;
    const length = text.length;
    while (index < length) {
        const code = text.charCodeAt(index);
        if (code === separator || code === lineFeed || code === carriageReturn) break;
        index += 1;
    }
    return index;
}

console.log(fieldEnd("abc,z", 0, 44), fieldEnd("abc\nz", 0, NaN), fieldEnd("abc\rz", 0, 65536));
console.log(fieldEnd("abc,z", -0.5, 44), 1 / fieldEnd(",z", -0, 44), fieldEnd("abc", 0, 10));

function scanBeforeInitialization(text: string): number {
    let index = 0;
    while (index < text.length) {
        const code = text.charCodeAt(index);
        if (code === 44 || code === lateDelimiter) break;
        index += 1;
    }
    return index;
}

console.log(scanBeforeInitialization(",a"), scanBeforeInitialization(""));
const lateDelimiter: number = 59;
console.log(scanBeforeInitialization("abc;"));
try {
    console.log(missingString[0][echo("computed key").length]);
} catch {
    console.log("missing index receiver");
}

const searchText = "ababa\uD83D\uDE00undefined";
console.log(searchText.indexOf("aba", 0.9), searchText.indexOf("aba", 1.9), searchText.indexOf("aba", Infinity));
console.log(searchText.lastIndexOf("aba", 1), searchText.lastIndexOf("aba", NaN), searchText.lastIndexOf("aba", -Infinity));
console.log(searchText.indexOf("", Infinity), searchText.lastIndexOf("", undefined), "".includes(""));
console.log(searchText.indexOf("\uDE00"), searchText.includes("ABA"), "a\u0301".includes("\u00E1"));
// @ts-expect-error An omitted search string is converted to "undefined".
console.log(searchText.indexOf());
console.log(searchText.includes(""[0]), searchText.lastIndexOf(""[0]));
// @ts-expect-error The extra argument is evaluated after needle and position.
console.log(searchText.lastIndexOf(echo("aba"), echo("search position").length - 15, void echo("discarded search argument")));
try {
    console.log(missingString[0].indexOf(echo("unreachable needle")));
} catch {
    console.log("missing search receiver");
}
