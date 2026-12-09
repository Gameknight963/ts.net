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
