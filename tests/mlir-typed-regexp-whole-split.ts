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
