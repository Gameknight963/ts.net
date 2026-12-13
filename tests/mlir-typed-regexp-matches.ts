export {};

const pattern = /(a)?()b/gi;
const result = pattern.exec("xB");
if (result && result.index === 1) {
    const alias = result;
    console.log(alias[0] ?? "missing");
    console.log(alias[0].length);
    console.log(alias[1] ?? "unmatched");
    console.log(alias[1] === undefined);
    console.log(alias[2] === "");
    console.log(alias[3] ?? "out of range");
    console.log(alias[0.5] ?? "fractional index");
    console.log(alias.length);
    console.log(alias.input);
}
console.log(pattern.lastIndex);
console.log(pattern.exec("xB") === null);
console.log(pattern.lastIndex);

const folded = /([s])/iu.exec("ſ");
if (folded !== null) console.log(folded[1] ?? "missing");

const iteration = /a/g;
let item = iteration.exec("aba");
while (null !== item) {
    console.log(item.index);
    item = iteration.exec("aba");
}

function unexpectedReplacement(): string {
    console.log("unexpected replacement argument");
    return "replacement";
}
const capturePattern = /(x)(y)?/;
const match = capturePattern.exec("x");
const replaceCapture = /x/g;
if (match) {
    console.log(match[1].replace(replaceCapture, "ok"), match.input.replace(replaceCapture, "input"));
    console.log(match[1].split(replaceCapture).length, match[2]?.trim() === undefined);
    try { console.log(match[2].replace(replaceCapture, unexpectedReplacement())); }
    catch { console.log("unmatched receiver"); }
}

const hasUndefinedText = /^undefined$/;
const emptyText = /^$/;
const captureText = /^(.*)$/;
const captureKinds = /(x)()(y)?/.exec("x");
if (captureKinds) {
    console.log(hasUndefinedText.test(captureKinds[3]), emptyText.test(captureKinds[2]));
    const chained = captureText.exec(captureKinds[3]);
    if (chained) console.log(chained[1], hasUndefinedText.test(chained[1]));
}

const noCapture = /z/.exec("x");
try {
    // @ts-expect-error Exercise the null match separately from a missing capture.
    console.log(hasUndefinedText.test(noCapture[1]));
} catch { console.log("missing match"); }

interface Metadata { index?: string; file?: string; columnCount?: number }

function collectMetadata(input: string): Metadata[] {
    const metadata: Metadata[] = [];
    const match = /^(index: )?(.*)$/.exec(input);
    if (match) {
        const row: Metadata = {};
        metadata.push(row);
        row.index = match[1];
        const columns = match[2].split("|", 2);
        row.file = columns[0];
        row.columnCount = columns.length;
    }
    return metadata;
}

const named = collectMetadata("index: old|new|extra")[0];
const unnamed = collectMetadata("new")[0];
console.log(named.index, named.file, named.columnCount);
console.log(unnamed.index === undefined, unnamed.file, unnamed.columnCount);

const firstCached = /(?<part>a)/g;
const secondCached = /(?<part>a)/g;
const firstHit = firstCached.exec("aa");
if (firstHit) console.log(firstHit[1], firstCached.lastIndex, secondCached.lastIndex);
const secondHit = secondCached.exec("aa");
if (secondHit) console.log(secondHit[1], firstCached.lastIndex, secondCached.lastIndex);
firstCached.lastIndex = 0;
console.log(firstCached.lastIndex, secondCached.lastIndex);

console.log(/^(.)$/.test("\n"), /^(.)$/s.test("\n"), /^(.)$/.test("\n"));
console.log(/^a$/.test("A"), /^a$/i.test("A"), /^a$/m.test("\na\n"), /^a$/.test("\na\n"));

function captureInput(text: string): string {
    console.log("input", text);
    return text;
}

function captureIndex(index: number): number {
    console.log("index", index);
    return index;
}

const optionalCapturePattern = /a()(b)?/g;
console.log(optionalCapturePattern.exec(captureInput("miss"))?.[captureIndex(2)] ?? "no match",
    optionalCapturePattern.lastIndex);
console.log(optionalCapturePattern.exec(captureInput("a"))?.[captureIndex(2)] === undefined,
    optionalCapturePattern.lastIndex);
optionalCapturePattern.lastIndex = 0;
console.log(optionalCapturePattern.exec(captureInput("ab"))?.[captureIndex(1)] ?? "no capture",
    optionalCapturePattern.lastIndex);
optionalCapturePattern.lastIndex = 0;
const optionalMatch = optionalCapturePattern.exec("ab");
console.log(optionalMatch?.[captureIndex(2)], optionalMatch?.[99] === undefined);
