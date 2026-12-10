export {};

const words: string[] = new Array<string>(3);
words[0] = "first";
Array.prototype[1] = "inherited";
console.log(words[1], words.join("|"));
console.log(words.slice(0, 3).join(","));
console.log(words.shift(), words.at(0), words.splice(1).length);
delete Array.prototype[1];
console.log(1 in words);
console.log("x1y2z".split(/\d/).join("|"));

const nestedWords = { lines: { short: ["first"] } };
Array.prototype[1] = "inherited";
console.log(nestedWords.lines.short[1]);
delete Array.prototype[1];
const escaped = nestedWords.lines.short;
escaped[0] = "changed";
console.log(nestedWords.lines.short[0]);

const partialCache = { first: ["first"] };
function readUnknownKey(useInherited: boolean): number {
    const key = useInherited ? "toString" : "first";
    return partialCache[key].length;
}
console.log(readUnknownKey(false), readUnknownKey(true));

const mutableKeys: string[] = ["first"];
function readAfterKeyMutation(ending: string): number {
    const key = ending;
    if (!mutableKeys.includes(key)) return -1;
    return partialCache[key as keyof typeof partialCache].length;
}
mutableKeys[0] = "toString";
console.log(readAfterKeyMutation("toString"));
