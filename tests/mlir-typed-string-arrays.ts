export {};

class Item {
    name: string = "";
    constructor(name: string) { this.name = name; }
}

const words: string[] = new Array<string>(3);
words[0] = "zero";
words[1] = "";
function read(index: number): string { return words[index]; }
console.log(words.length, read(0), read(1), read(2));
function forward(value: string): string { return value; }
const stored = words[2];
function held(): string { return stored; }
console.log(forward(words[2]), held(), forward(""));
console.log(words.join("|"));

const missing = new Item(words[2]);
const found = new Item(words[1]);
console.log(missing.name, found.name.length);
try { console.log(missing.name.length); } catch { console.log("missing name"); }

const alias = words;
function effect(): string {
    console.log("evaluated");
    return "next";
}
// @ts-expect-error The stored undefined remains distinct from an empty string.
alias[0] = void effect();
alias[1.5] = "fraction";
alias[-1] = "negative";
const keys: number[] = [];
alias[keys[0]] = "undefined key";
console.log(alias[1.5], alias[-1], words[keys[0]], words.join("|"));
function countCharacters(limit: number): number {
    let total = 0;
    for (let i = 0; i < limit; i++) total += (alias[(i - 1) | 0] ?? "").length;
    return total;
}
console.log(countCharacters(3));
console.log(words.push(effect(), "tail"), words.pop(), alias.length);

const appended: string[] = [];
console.log(appended.push("a", "", "c", "d"), appended.push("e"), appended[4], appended.join("|"));
const reset: string[] = [];
reset.push("first");
console.log(reset.pop(), reset.length, reset.push("second"), reset[0]);

const direct: string[] = ["one", "two"];
console.log(direct.join(), new Array<string>(effect(), "last").join());
const sparse: string[] = new Array<string>(4294967294);
try { sparse.push("end", "property", "second property"); }
catch { console.log(sparse.length, sparse[4294967294], sparse[4294967295], sparse[4294967296]); }
try { const invalid = new Array<string>(-1); console.log(invalid.length); }
catch { console.log("invalid length"); }

let changing: Item[] = [];
let retained: Item[] = [];
function replaceList(): string {
    retained = changing;
    changing = [new Item("replacement")];
    return "appended";
}
function appendWhileReplacing(): number {
    changing = [];
    for (let i = 0; i < 2; i++) changing.push(new Item(replaceList()));
    return retained.length + changing.length;
}
console.log(appendWhileReplacing());

function noAppend(): number {
    const items: Item[] = [];
    for (let i = 0; i < 0; i++) items.push(new Item(late[i]));
    return items.length;
}
function appendBeforeNames(): number {
    const items: Item[] = [];
    for (let i = 0; i < 1; i++) items.push(new Item(late[i]));
    return items.length;
}
console.log(noAppend());
try { appendBeforeNames(); } catch { console.log("names not initialized"); }
const late: string[] = ["defined"];
console.log(appendBeforeNames());

const fields = "a,,b,".split(",");
const fieldAlias = fields;
const tail = fieldAlias.slice(-3);
fields[2] = "changed";
console.log(fields.length, fields.join("|"), tail.join("|"));
fields[7] = "far";
console.log(fields.slice(3, 8).join("|"), fields.slice(8, 3).length);
console.log("a::é::z".split("::", 2).join("|"));
console.log("x:y:z".split(":", 1)[0], "x:y:z".split(":", 0).length);
console.log("x:y:z".split(":", -1).length, "x:y:z".split(":", 4294967297).join("|"));
console.log("x:y:z".split(":", NaN).length, "x:y:z".split(":", Infinity).length);
console.log("".split("").length, "".split(",").length);
// @ts-expect-error An omitted separator is valid at runtime.
console.log("a,b".split().join("|"));
// @ts-expect-error An undefined separator keeps the whole string.
console.log("a,b".split(void effect(), undefined).join("|"));
const units = "\uD83D\uDE00".split("");
console.log(units.length, units[0].charCodeAt(0), units[1].charCodeAt(0));

const separators = /(,)|(;)/gy;
separators.lastIndex = 5;
const captured = "a,b;c".split(separators);
console.log(captured.length, captured.join("|"), captured[2] === undefined, captured[4] === undefined);
console.log("a,b;c".split(separators, 2).join("|"), "a,b;c".split(separators, 0).length, separators.lastIndex);
console.log("a,,b,".split(/,/).slice(1).join("|"), "a,b,c".split(/,/, 4294967297).join("|"));
console.log("".split(/(?:)/).length, "".split(/,/).length, "ab".split(/(?=b)/).join("|"));
console.log("\ud83d\ude00".split(/(?:)/).length, "\ud83d\ude00".split(/(?:)/u).length);
console.log("a\u212Ab".split(/(k)/iu)[1] === "\u212A", "ab".split(/()/)[1] === "");

const edits = "a,b,c,d".split(",");
const editsAlias = edits;
// @ts-expect-error The extra argument is evaluated even though shift takes none.
console.log(edits.shift(effect()), editsAlias.at(-1.5), edits.at(Infinity));
const removed = editsAlias.splice(-2);
removed[0] = "new";
console.log(edits.join("|"), removed.join("|"), edits.at(NaN));
// @ts-expect-error No arguments remove nothing.
console.log(edits.splice().length, edits.length);
// @ts-expect-error An explicit undefined starts at zero.
console.log(edits.splice(undefined).join("|"), edits.length, edits.shift());

const distant: string[] = new Array<string>(65538);
distant[32768] = "formerly sparse";
distant[8191] = "grow";
distant[16383] = "grow";
distant[32767] = "dense";
distant[65537] = "last";
distant[-1] = "own property";
console.log(distant.shift(), distant.at(32766), distant.at(32767), distant.at(-1), distant[-1]);
console.log(distant.splice(-2).join("|"), distant.length, distant.at(-1));
const huge: string[] = new Array<string>(4294967294);
huge[4294967293] = "wide end";
console.log(huge.at(-1), huge.splice(-1).join("|"), huge.length);

function reportIndex(index: number): number {
    console.log(index);
    return index;
}
const optionalText = " , label".split(",");
// @ts-expect-error A present empty result still evaluates the extra argument.
console.log(optionalText.at(reportIndex(0))?.trim(void effect()) === "");
// @ts-expect-error An absent receiver skips argument evaluation.
console.log(optionalText.at(reportIndex(9))?.trim(void effect()) ?? "missing");
console.log(optionalText.at(-1)?.trimStart(), optionalText.at(9)?.toUpperCase() === undefined);

function arrayResult(input: string, clipped: boolean): string[] {
    const result = input.split(",");
    if (clipped) return result.slice(1);
    return result;
}
function forwardArray(input: string): string[] {
    return arrayResult(input, true);
}
const returned = forwardArray("a,b,c");
const returnedAlias = returned;
console.log(returnedAlias.shift(), returned.join("|"), arrayResult("x", false).at(0));
console.log(forwardArray("a,b,c").join("|"));

function sharedArray(): string[] { return returned; }
const sharedReturn = sharedArray();
sharedReturn[3] = "end";
console.log(sharedArray().join("|"), returned.at(-1));

function lines(text: string): string[] {
    if (text === "") return [];
    return text.trim() ? text.split("\n") : [];
}
function arrayChoice(flag: boolean): boolean {
    console.log("condition", flag);
    return flag;
}
const firstEmpty = lines("");
const secondEmpty = lines(" ");
firstEmpty.push("own");
console.log(firstEmpty.join("|"), secondEmpty.length, lines("a\nb").join("|"));
const selected: string[] = arrayChoice(false) ? [effect()] : (arrayChoice(true) ? lines("row") : []);
console.log(selected.join("|"));
function chosenSlice(flag: boolean): string[] {
    return (flag ? lines("a\nb") : []).slice(1);
}
console.log(chosenSlice(true).join("|"), chosenSlice(false).length);

function fallbackHeaders(text: string): string[] {
    console.log("fallback", text);
    if (text === "fail") throw new Error(text);
    return text.split("|");
}

function headerLengths(usePrimary: boolean): number {
    let total = 0;
    for (let iteration = 0; iteration < 2; iteration++) {
        let headers: string[] | undefined;
        if (usePrimary && iteration === 0) headers = [];
        try {
            headers ??= fallbackHeaders("fail");
        } catch {
            console.log("retry");
        }
        headers ??= fallbackHeaders("one|two");
        total += headers.length;
        console.log(headers.length, headers[0] === undefined);
        for (const name of headers) console.log(name);
    }
    return total;
}

function readHeadersEarly(ready: boolean): number {
    let headers: string[] | undefined;
    if (ready) headers = fallbackHeaders("present");
    try {
        // @ts-expect-error Exercise the missing receiver, including key evaluation.
        console.log(headers[reportIndex(0)]);
    } catch {
        console.log("missing headers");
    }
    headers ??= fallbackHeaders("late");
    return headers.length;
}

console.log(headerLengths(true), headerLengths(false));
console.log(readHeadersEarly(false), readHeadersEarly(true));

const searchable: string[] = new Array<string>(4);
searchable[1] = "xyz";
searchable[3] = "undefined";
console.log(searchable.includes("xyz", -3.8), searchable.includes("xyz", -2));
console.log(searchable.includes("xyz", 0 / 0), searchable.includes("xyz", 1 / 0));
console.log(searchable.includes("undefined", -1));
// @ts-expect-error Holes match undefined at runtime.
console.log(searchable.includes(undefined, 2), searchable.includes(undefined, 3));
// @ts-expect-error The extra argument appends the needle before the search.
console.log(searchable.includes("tail", 4, searchable.push("tail")));

const sparseSearch: string[] = [];
sparseSearch[4294967294] = "far";
console.log(sparseSearch.includes("far", -2), sparseSearch.includes("absent", -2));
// @ts-expect-error A sparse hole is also undefined.
console.log(sparseSearch.includes(undefined));

const lineEndings = ["\n", "\r", "\r\n"] as const;
console.log(lineEndings.includes("\r\n"), lineEndings.includes("\n", 1));

let prefixArguments = 0;
function prefixNeedle(): string {
    prefixArguments++;
    return "o";
}
function hasPrefix(input: string, index: number): boolean | undefined {
    const words = input.split("|");
    return words[index]?.startsWith(prefixNeedle());
}
console.log(hasPrefix("one|two", 4), prefixArguments);
console.log(hasPrefix("one|two", 0), hasPrefix("one|two", 1), prefixArguments);

const boundaryText = "éabc";
console.log(boundaryText.startsWith("a", 1.9), boundaryText.startsWith("é", -Infinity));
console.log(boundaryText.startsWith("", Infinity), boundaryText.startsWith("a", NaN));
console.log(boundaryText.endsWith("bc"), boundaryText.endsWith("bc", NaN));
console.log(boundaryText.endsWith("a", 2.8), boundaryText.endsWith("bc", undefined));
console.log(boundaryText.substr(-3, 2.9), boundaryText.substr(1, NaN), boundaryText.substr(-2));
console.log(boundaryText.substr(Infinity, 2), boundaryText.substr(-Infinity, 1), boundaryText.substr(1, -2));
console.log(JSON.stringify("é\"\n\t\\\ud800"), JSON.stringify(""));
const jsonWords = "left".split("|");
console.log(JSON.stringify(jsonWords[0]), JSON.stringify(jsonWords[1]), JSON.stringify(undefined));

function readLineCache(index: number): number {
    const line = lineCache.blank["\r\n"][index];
    return line === undefined ? -1 : line.length;
}

try { readLineCache(0); } catch { console.log("line cache before initialization"); }

const lineCache = {
    blank: {
        "\r\n": new Array(3).fill(0).map((_: number, index: number): string => {
            return "\r\n" + " ".repeat(index);
        }),
        "\n": ["first", "second"],
    },
    tab: { "\n": [""] },
};

console.log(lineCache.blank["\r\n"].length, lineCache.blank["\n"][1], lineCache.tab["\n"].length);
console.log(readLineCache(0), readLineCache(2), readLineCache(3), readLineCache(-1), readLineCache(0.5));

const alternateLineCache = {
    blank: { "\n": ["one", "two"] },
    tab: { "\n": ["three"] },
};

function chooseLineCache(useTabs: boolean): boolean {
    console.log("select line cache", useTabs);
    return useTabs;
}

function countSelectedLines(useTabs: boolean): number {
    const indent = useTabs ? "tab" : "blank";
    const count = (): number => alternateLineCache[indent]["\n"].length;
    return count();
}

console.log(alternateLineCache[chooseLineCache(false) ? "tab" : "blank"]["\n"].length);
console.log(countSelectedLines(true), countSelectedLines(false));

const supportedBreaks = ["\n", "\r\n"] as const;

function guardedLineLength(ending: string, index: number): number {
    const key = ending;
    const isSupported = supportedBreaks.includes(key as (typeof supportedBreaks)[number]);
    const read = (): number => {
        if (!isSupported || index > lineCache.blank[key as keyof typeof lineCache.blank].length)
            return -1;
        const line = lineCache.blank[key as keyof typeof lineCache.blank][index];
        return line === undefined ? -2 : line.length;
    };
    return read();
}

console.log(guardedLineLength("\n", 1), guardedLineLength("\r\n", 3), guardedLineLength("\r", 0));
console.log(guardedLineLength("\n", 12));

function resizeLines(length: number): void {
    const lines = "one,two,three".split(",");
    try {
        const written = (lines.length = length);
        console.log(1 / written, lines.length, lines[0], lines[2]);
        lines.length = 3;
        console.log(lines[1], lines[2]);
    } catch {
        console.log("invalid length", lines.length);
    }
}

resizeLines(1);
resizeLines(5);
resizeLines(-0);
resizeLines(4294967295);
resizeLines(1.5);
resizeLines(-1);
resizeLines(4294967296);
resizeLines(NaN);

function truncateSparseLines(): void {
    const lines = ["first", "removed"];
    lines[100000] = "sparse";
    lines.length = 1;
    lines.length += 100000;
    console.log(lines.length, lines[0], lines[1], lines[100000]);
}

truncateSparseLines();
