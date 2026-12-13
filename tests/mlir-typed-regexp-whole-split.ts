export {};

function lineSplit(text: string, limit?: number): void {
    const delimiter = /(\r\n|\n)/gy;
    delimiter.lastIndex = 5;
    const parts = text.split(delimiter, limit);
    console.log(parts.length, parts[0], parts[1], parts[2], parts[3], parts[4], delimiter.lastIndex);
}

lineSplit("a\r\n\nb\n");
lineSplit("");
lineSplit("plain");
lineSplit("a\nb", 0);
lineSplit("a\nb", 1);
lineSplit("a\nb", 2);
lineSplit("a\nb", 3);
lineSplit("a\nb", -1);
lineSplit("a\nb", NaN);
lineSplit("a\nb", 4294967297);

function emptyCapture(text: string): void {
    const parts = text.split(/(x|)/);
    console.log(parts.length, parts[0], parts[1], parts[2], parts[3], parts[4]);
}

emptyCapture("");
emptyCapture("ab");
emptyCapture("axxb");
emptyCapture("ax");

function otherCaptures(text: string): void {
    const optional = text.split(/(x)?/);
    const alternative = text.split(/(x)|(y)/);
    console.log(optional.length, optional[1], alternative.length, alternative[1], alternative[2], alternative[3]);
}
otherCaptures("axby");

const unicode = "\ud83d\ude00a".split(/()/u);
const folded = "\u017f".split(/(s)/iu);
const anchors = "a\nb".split(/(^)/m);
console.log(unicode.length, unicode[0], unicode[1], unicode[2]);
console.log(folded.length, folded[0], folded[1], folded[2]);
console.log(anchors.length, anchors[0], anchors[1], anchors[2]);

const longerFirst = "zababaq".split(/(ab|a)/);
const shorterFirst = "zababaq".split(/(a|ab)/);
const earlierPosition = "zabq".split(/(b|ab)/);
console.log(longerFirst.length, longerFirst[1], longerFirst[3], longerFirst[5]);
console.log(shorterFirst.length, shorterFirst[1], shorterFirst[2], shorterFirst[3]);
console.log(earlierPosition.length, earlierPosition[0], earlierPosition[1], earlierPosition[2]);

const escaped = "a\tb|c\\d".split(/(\t|\||\\)/);
const caseInsensitive = "zaBq".split(/(ab|a)/i);
console.log(escaped.length, escaped[1], escaped[3], escaped[5], escaped[6]);
console.log(caseInsensitive.length, caseInsensitive[1], caseInsensitive[2]);

const sharedEnd = "a||aa|a";
const endsFirst = sharedEnd.split(/(\||a\|)/);
const endsSecond = sharedEnd.split(/(a\||\|)/);
console.log(endsFirst.join(":"), endsSecond.join(":"));
console.log(sharedEnd.split(/(\||a\|)/, 1).join(":"), sharedEnd.split(/(\||a\|)/, 2).join(":"));
const sameCharacter = "zaa";
console.log(sameCharacter.split(/(a|aa)/).join(":"), sameCharacter.split(/(aa|a)/).join(":"));

function indexedCaptures(input: string): void {
    const text = input, parts = text.split(/(x)(y)?/);
    console.log(parts[4], parts[1], parts[0], parts[2], parts[3]);
}
indexedCaptures("prex-midxy-tail");
indexedCaptures("plain");
indexedCaptures("");

function indexedSeparators(text: string): void {
    const delimiter = /(\r\n|\n)/gy;
    delimiter.lastIndex = 5;
    console.log(text.split(delimiter)[1], delimiter.lastIndex);
    console.log(text.split(/()/u)[2], text.split(/(s)/iu)[1], text.split(/(x|)/)[3]);
    console.log(text.split(/x/)[0], text.split(/x/, 1)[1]);
}
indexedSeparators("\ud83d\ude00x\r\nx");

function firstSplitCaptures(input: string): void {
    const text = input, parts = text.split(/(x)(?:\(([()])\))?/);
    console.log(parts[2], parts[1]);
    console.log(text.split(/(a?)/)[1]);
}
firstSplitCaptures("firstx-nextx(()");
firstSplitCaptures("prex(()tail");
firstSplitCaptures("ba");
firstSplitCaptures("");

function laterSplitIndex(text: string): void {
    const parts = text.split(/(x)/);
    console.log(parts[3], parts[1]);
}
laterSplitIndex("axbx");

function decimalCaptures(input: string): void {
    const columns = input.split(/@(\d+)(?::(\d+))?;(\d+)(?::(\d+))?@/);
    console.log(columns[1], columns[2], columns[3], columns[4]);
    const ambiguous = input.split(/@(\d+)(?::(\d+))?:(\d+)@/);
    console.log(ambiguous[1], ambiguous[2], ambiguous[3]);
    const adjacent = input.split(/@(\d+)(\d+)@/);
    console.log(adjacent[1], adjacent[2]);
}
decimalCaptures("@01;2@");
decimalCaptures("invalid @1:;2@ prefix @01:9;2:0@ suffix @9;8@");
decimalCaptures("@?;2@ @4;2:7@");
decimalCaptures("@1:2:3@ @12@");
decimalCaptures("");
