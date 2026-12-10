export {};

interface Item { value: number }
type Read = (item: Item, extra: number) => number;

function effect(label: number, value: number): number {
    console.log(label, value);
    return value;
}

const add: Read = (item: Item, extra: number): number => effect(1, item.value + extra);
const subtract: Read = (item: Item, extra: number): number => effect(2, item.value - extra);

function invoke(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}

function run(): number {
    const local: Read = (item: Item, extra: number): number => effect(3, item.value * extra);
    return invoke(add, { value: effect(4, 7) }, effect(5, 3))
        + invoke(subtract, { value: 7 }, 3)
        + invoke(local, { value: 7 }, 3)
        + invoke((item: Item, extra: number): number => item.value / extra, { value: 9 }, 3);
}
console.log(run());

function invokeOne(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}
function callLater(): number {
    return invokeOne(later, { value: effect(7, 6) }, 2);
}
try { callLater(); } catch { console.log(6); }
const later: Read = (item: Item, extra: number): number => item.value - extra;
console.log(callLater());

interface Token { raw: string }
type PickToken = (token: Token) => Token | undefined;
try { readTokens(1); } catch { console.log("token table not initialized"); }
const tokens: Token[] = [{ raw: "" }, { raw: "one" }, { raw: "two" }, { raw: "three" }];
const pick: PickToken = (token: Token): Token | undefined => token.raw.length === 0 ? undefined : token;

function invokeToken(callback: PickToken, token: Token): Token | undefined {
    return callback(token);
}

function readTokens(key: number): number {
    const token: Token = tokens[3 & key];
    const selected: Token | undefined = invokeToken(pick, token);
    console.log(selected === undefined, selected === token);
    return key;
}
readTokens(0);
readTokens(-1);
readTokens(6);
const firstToken: Token = tokens[1];
console.log(invokeToken(pick, firstToken) === firstToken);

interface ArchiveEntry { name: string; size: number }
interface ArchiveOptions { include?: (entry: ArchiveEntry) => boolean }

function entryName(size: number): string {
    console.log("entry", size);
    return "sample";
}

function includeEntry(size: number, options?: ArchiveOptions): boolean {
    const include = options && options.include;
    return !include || include({ name: entryName(size), size });
}

function includeSample(size: number): boolean {
    return includeEntry(size, {
        include: (entry: ArchiveEntry): boolean => entry.name === "sample" && entry.size > 0
    });
}

console.log(includeEntry(0), includeEntry(0, {}), includeEntry(0, undefined), includeSample(3), includeSample(0));

let namedFiltersRun = 0;

function includeNamedEntry(size: number, options?: ArchiveOptions): boolean {
    const include = options && options.include;
    return !include || include({ name: entryName(size), size });
}

console.log(includeNamedEntry(0), includeNamedEntry(0, {}), includeNamedEntry(3, { include: namedFilter }));
console.log(includeNamedEntry(0, { include: namedFilter }), namedFiltersRun);

function useModuleOptions(size: number): boolean {
    return includeNamedEntry(size, namedOptions);
}

try { useModuleOptions(4); } catch { console.log("options not initialized"); }
const namedOptions: ArchiveOptions = { include: namedFilter };
console.log(useModuleOptions(4), useModuleOptions(0));

function useLocalOptions(size: number): boolean {
    const options: ArchiveOptions = { include: namedFilter };
    const absent: ArchiveOptions = {};
    return includeNamedEntry(size, options) && includeNamedEntry(0, absent);
}

console.log(useLocalOptions(1), namedFiltersRun);

function namedFilter(entry: ArchiveEntry): boolean {
    namedFiltersRun++;
    return entry.name === "sample" && entry.size > 0;
}

function matchSize(size: number, options?: ArchiveOptions): boolean {
    const include = options && options.include;
    return !include || include({ name: entryName(size), size });
}

function smallEntry(entry: ArchiveEntry): boolean { return entry.size < 4; }
function largeEntry(entry: ArchiveEntry): boolean { return entry.size >= 4; }

function withSmallOptions(size: number): boolean {
    return matchSize(size, smallOptions);
}

try { withSmallOptions(5); } catch { console.log("size options not initialized"); }
const smallOptions: ArchiveOptions = { include: smallEntry };

console.log(matchSize(2), matchSize(2, {}), withSmallOptions(2), withSmallOptions(5));
console.log(matchSize(2, { include: largeEntry }), matchSize(5, { include: largeEntry }));

function conditionalSize(size: number, enabled: boolean): boolean {
    return matchSize(effect(21, size), effect(22, size) < 4 ? { include: smallEntry }
        : enabled ? { include: largeEntry } : undefined);
}

let rememberedSize = 1;
const rememberedOptions: ArchiveOptions = rememberedSize < 4 ? { include: smallEntry } : { include: largeEntry };
rememberedSize = 5;
console.log(conditionalSize(2, true), conditionalSize(5, true), conditionalSize(5, false));
console.log(matchSize(2, rememberedOptions), matchSize(5, rememberedOptions));
console.log(includeNamedEntry(3, effect(23, 0) > 0 ? { include: namedFilter } : undefined));

type Notice = (code: number) => void;

function notify(callback: Notice, code: number): number {
    callback(effect(31, code));
    return code;
}

const firstNotice: Notice = (code: number): void => {
    if (code === 0) return;
    console.log("first notice", code);
};

function notifyLater(): number {
    return notify(laterNotice, 8);
}

try { notifyLater(); } catch { console.log("notice not initialized"); }
const laterNotice: Notice = (code: number): void => { console.log("later notice", code); };
console.log(notifyLater(), notify(firstNotice, 0), notify(firstNotice, 5));
try {
    notify((code: number): void => {
        console.log("throwing notice", code);
        throw new Error("stop");
    }, 2);
} catch { console.log("notice threw"); }

function signal(callback: () => void): number {
    callback();
    return 0;
}

signal((): void => { console.log("zero argument notice"); });
signal((): void => { console.log("another zero argument notice"); });

function signalOnce(callback: () => void): number {
    callback();
    return 1;
}

console.log(signalOnce((): void => { console.log("direct notice"); }));

function notifyOptional(code: number, callback?: Notice): number {
    if (callback) {
        callback(effect(41, code));
    }
    return code;
}

function namedNotice(code: number): void {
    console.log("named notice", code);
}

console.log(notifyOptional(1), notifyOptional(2, undefined), notifyOptional(3, namedNotice));
console.log(notifyOptional(4, (code: number): void => { console.log("inline notice", code); }));

function signalOptional(callback?: () => void): number {
    if (callback) callback();
    return 2;
}

console.log(signalOptional(), signalOptional((): void => { console.log("optional direct notice"); }));

function maybeThrow(value: number): number {
    console.log("extra argument", value);
    if (value === 0) throw new Error("extra argument failed");
    return value;
}

function send(callback: (code: number, extra: number) => void, extra: number): number {
    callback(effect(51, 7), maybeThrow(extra));
    return extra;
}

console.log(send((code: number): void => { console.log("received first", code); }, 1));
try {
    send((code: number): void => { console.log("received second", code); }, 0);
} catch { console.log("callback skipped"); }

function sendSignal(callback: (ignored: void) => void): number {
    callback(void effect(52, 9));
    return 3;
}

console.log(sendSignal((): void => { console.log("received signal"); }));

function shouldEnter(offset: number, begin?: (offset: number, line: number) => boolean): boolean {
    if (begin) return begin(offset, effect(53, 1));
    return true;
}

console.log(shouldEnter(0), shouldEnter(0, (offset: number): boolean => offset > 0));
