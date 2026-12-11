export {};

function make(base: number): (value: number) => number {
    return value => value + base;
}

function keep(base: number): (_: number) => number {
    return _ => base;
}

function identity(): (value: number) => number { return value => value; }
function subtract(base: number): (value: number) => number { return value => value - base; }

function argument(): number {
    console.log("extra argument");
    return 99;
}

const seven = make(7);
const ten = make(10);
const slots: number[] = new Array<number>(1);
const missing = keep(slots[0]);
const capturedless = identity();
const minusOne = subtract(1);
const minusTwo = subtract(2);

function beforeInitialization(): number {
    return later(argument());
}
try { console.log(beforeInitialization()); }
catch { console.log("uninitialized"); }
const later = keep(40);

function work(): number {
    let local = make(20);
    console.log(seven(5), ten(5), local(2), make(30)(3));
    // @ts-expect-error The extra argument is evaluated and ignored.
    console.log(local(3, argument()));
    // @ts-expect-error JavaScript supplies undefined for an omitted argument.
    console.log(local());
    console.log(missing(1));
    console.log(minusOne(9), minusTwo(9));
    console.log(capturedless(6), later(2));
    // @ts-expect-error Extra arguments to the factory are evaluated too.
    console.log(make(50, argument())(1));
    return local(4);
}

console.log(work());

type Notice = (value: number) => void;

function offsetNotice(callback: Notice, offset: number): Notice {
    return (value: number): void => { callback(value + offset); };
}

const firstNotice = offsetNotice((value: number): void => { console.log("first", value); }, 2);
const secondNotice = offsetNotice((value: number): void => { console.log("second", value); }, 7);
firstNotice(10);
secondNotice(10);
firstNotice(0);

function namedNotice(value: number): void { console.log("named", value); }
const thirdNotice = offsetNotice(namedNotice, 5);
thirdNotice(10);

function forwardNotice(callback: Notice): Notice {
    return (value: number): void => { callback(value); };
}
function printForwarded(value: number): void { console.log("forwarded", value); }
forwardNotice(printForwarded)(12);

function guardedNotice(offset: number, callback?: Notice): Notice {
    return (value: number): void => {
        if (callback) callback(value + offset);
    };
}

function printNotice(value: number): void { console.log("guarded", value); }
function printOtherNotice(value: number): void { console.log("other", value); }
const silentNotice = guardedNotice(90);
const activeNotice = guardedNotice(20, printNotice);
const otherNotice = guardedNotice(30, printOtherNotice);
silentNotice(1);
activeNotice(1);
otherNotice(1);
guardedNotice(40, undefined)(2);

function chooseNotice(offset: number, callback?: Notice): Notice {
    return callback
        ? (value: number): void => { callback(value + offset); }
        : (value: number): boolean => { console.log("disabled", value); return true; };
}

function firstChoice(value: number): void { console.log("first choice", value); }
function secondChoice(value: number): void { console.log("second choice", value); }
const disabled = chooseNotice(99);
const choiceOne = chooseNotice(10, firstChoice);
const choiceTwo = chooseNotice(20, secondChoice);
disabled(1);
choiceOne(1);
choiceTwo(1);
choiceOne(2);
chooseNotice(50, undefined)(3);

function chooseNumber(offset: number, fallback: number, callback?: (value: number) => number): (value: number) => number {
    return callback
        ? (value: number): number => callback(value + offset)
        : (value: number): number => value + offset + fallback;
}
function adjust(value: number): number { return value * 2; }
console.log(chooseNumber(4, 200)(5), chooseNumber(4, 200, adjust)(5));

function noticeArgument(value: number): number {
    console.log("argument", value);
    if (value === 4) throw new Error("argument failed");
    return value + 1;
}

function conditionalNotice(callback?: Notice): Notice {
    return callback
        ? (value: number) => value >= 0 && callback(noticeArgument(value))
        : (_value: number) => true;
}
function reportNotice(value: number): void { console.log("notice", value); }
const report = conditionalNotice(reportNotice);
conditionalNotice()(4);
report(-1);
report(2);
try { report(4); } catch { console.log("argument failed"); }

function eitherNotice(callback?: Notice): Notice {
    return callback
        ? (value: number) => value <= 0 || (value > 2 ? callback(value) : void callback(value + 2))
        : (_value: number): void => {};
}
const either = eitherNotice((value: number): void => { console.log("either notice", value); });
either(-1);
either(1);
either(4);

function localWrappedNotice(offset: number): number {
    function optional(delta: number, callback?: Notice): Notice {
        return callback
            ? (value: number) => value >= 0 && callback(value + delta)
            : (_value: number) => true;
    }
    function required(callback: Notice): Notice {
        return (value: number): void => { callback(value * 2); };
    }
    const noNotice = optional(100);
    const one = optional(offset, (value: number): void => { console.log("local optional", value); });
    const two = required((value: number): void => { console.log("local required", value); });
    noNotice(4);
    one(-1);
    one(4);
    two(4);
    return offset;
}
console.log(localWrappedNotice(7));

type Visitor = { onBegin?: (offset: number) => boolean; onValue?: Notice; onAfter?: Notice; onClose?: Notice };

function observeVisitor(value: number, visitor: Visitor): number {
    function wrapBegin(callback?: (offset: number) => boolean): (offset: number) => boolean {
        return callback ? (offset: number): boolean => callback(offset) : (_offset: number): boolean => true;
    }
    function wrapValue(callback?: Notice): Notice {
        return callback ? (item: number): void => { callback(item); } : (_item: number): void => {};
    }
    function wrapClose(callback?: Notice): Notice {
        return callback
            ? (item: number): void => { callback(item + value); }
            : (item: number) => { console.log("closed", item); return 21; };
    }
    const begin = wrapBegin(visitor.onBegin);
    const onValue = wrapValue(visitor.onValue);
    const onAfter = wrapValue(visitor.onAfter);
    if (begin(0)) onValue(value);
    onAfter(value);
    const close = wrapClose(visitor.onClose);
    console.log(close(value));
    return value;
}
function suppressValue(offset: number): boolean {
    console.log("begin", offset);
    return false;
}
function firstValue(value: number): void { console.log("first value", value); }
function secondValue(value: number): void { console.log("second value", value); }
console.log(observeVisitor(1, { onValue: firstValue, onBegin: suppressValue }));
console.log(observeVisitor(2, { onAfter: firstValue, onValue: secondValue }));
console.log(observeVisitor(3, { onBegin: undefined, onValue: firstValue }));
console.log(observeVisitor(4, {}));

function sharedVisitor(visitor: Visitor): number {
    let count = 0;
    let active = true;

    function wrapValue(callback?: Notice): Notice {
        return callback ? (value: number): void => {
            count += value;
            active = !active;
            callback(count);
        } : (_value: number): void => {};
    }
    function wrapAfter(callback?: Notice): Notice {
        return callback ? (value: number): void => {
            if (active) callback(count + value);
        } : (_value: number): void => {};
    }

    const value = wrapValue(visitor.onValue);
    const after = wrapAfter(visitor.onAfter);
    value(1);
    after(100);
    try { value(2); } catch { console.log("caught", count); }
    after(100);
    value(4);
    after(100);
    return count;
}
function checkedCount(value: number): void {
    console.log("count", value);
    if (value === 3) throw new Error("stop");
}
function trackedCount(value: number): void { console.log("after count", value); }
console.log(sharedVisitor({ onValue: checkedCount, onAfter: trackedCount }));

function makeCursor(start: number): { advance: () => number; position: () => number } {
    let offset = start;
    return {
        advance: (): number => ++offset,
        position: (): number => offset,
    };
}

function cursorVisitor(start: number): number {
    const cursor = makeCursor(start);
    function advanceOwner(): number { return cursor.advance(); }
    function readOwner(): number { return cursor.position(); }
    function wrapAdvance(callback?: Notice): Notice {
        return callback
            ? (_delta: number): void => { callback(cursor.advance()); }
            : (_delta: number): void => {};
    }
    function wrapRead(callback?: Notice): Notice {
        return callback
            ? (delta: number): void => { callback(cursor.position() + delta); }
            : (_delta: number): void => {};
    }
    const advance = wrapAdvance((value: number): void => { console.log("advance", value); });
    const read = wrapRead((value: number): void => { console.log("read", value); });
    advanceOwner();
    read(0);
    advance(0);
    read(10);
    return readOwner();
}
console.log(cursorVisitor(5), cursorVisitor(30));

function omittedWrapper(offset: number): number {
    function wrap(callback?: Notice): Notice {
        return callback
            ? (value: number): void => {
                const readers = [(): number => value + offset];
                callback(readers[0]());
            }
            : (value: number) => { console.log("fallback", value); return 64; };
    }
    const first = wrap();
    const second = wrap(undefined);
    console.log(first(1), second(2));
    return offset;
}
console.log(omittedWrapper(40));
function observeIgnoredSupplier(text: string): number {
    type Notice = (offset: number, path: () => number, length: number) => void;
    function wrap(callback?: Notice): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset, () => path + 1, (console.log("length", offset + 1), offset + 1)); }
            : (_offset: number): void => {};
    }
    const report = wrap((offset: number): void => { console.log("offset", offset); });
    report(text.length);
    const path: number = text.length;
    return path;
}
console.log(observeIgnoredSupplier("sample"));

function observeIgnoredArraySupplier(text: string): number {
    type Notice = (offset: number, path: () => string[]) => void;
    const path: string[] = [text];
    function wrap(callback?: Notice): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset, () => path.slice()); }
            : (_offset: number): void => {};
    }
    const report = wrap((offset: number): void => { console.log(offset); });
    report(text.length);
    return path[0]!.length;
}
console.log(observeIgnoredArraySupplier("sample"));

function observeBooleanResult(value: number): number {
    type Callback = (value: number) => boolean | void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback ? (value: number): void => {
            let result: boolean | void = callback(value);
            console.log(false === result, result !== true);
        } : (_value: number): void => {};
    }
    const report = wrap((input: number): boolean => input > 5);
    report(value);
    report(value + 1);
    return value;
}
console.log(observeBooleanResult(5));

function observeVoidResult(value: number): number {
    type Callback = (value: number) => boolean | void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback ? (value: number): void => {
            console.log(false !== callback(value));
            let result: boolean | void = callback(value + 1);
            console.log(result === false, true !== result);
        } : (_value: number): void => {};
    }
    const report = wrap((input: number): void => { console.log("callback", input); });
    report(value);
    return value;
}
console.log(observeVoidResult(8));

function observeLocalWrapperHelpers(value: number): number {
    type Callback = (value: number, index: number) => void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback
            ? (input: number): void => { callback(input, input + 1); }
            : (input: number): void => { console.log("missing", input); };
    }
    const report = wrap((input: number): void => { console.log("report", input); });
    const alias = report;
    function readFirst(input: number): void { alias(input); }
    function readSecond(input: number): number {
        alias(input + 1);
        return input + 1;
    }
    readFirst(value);
    return readSecond(value);
}
console.log(observeLocalWrapperHelpers(10));

function observeOmittedWrapperHelper(value: number): number {
    type Callback = (value: number) => void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback
            ? (input: number): void => { callback(input); }
            : (input: number): void => { console.log("omitted", input); };
    }
    const report = wrap();
    function read(input: number): void { report(input); }
    read(value);
    return value;
}
console.log(observeOmittedWrapperHelper(20));

function runRecursiveWrapperHelpers(seed: number): number {
    type Callback = (value: number) => void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback
            ? (value: number): void => { callback(value); }
            : (_value: number): void => {};
    }
    const report = wrap((value: number): void => { console.log("recursive", value); });
    let total: number = seed;
    function parseValue(remaining: number): number {
        return remaining === 0 ? total : parsePart(remaining - 1);
    }
    function parsePart(remaining: number): number {
        total += remaining;
        report(total);
        return parseValue(remaining);
    }
    function start(): number { return parseValue(3); }
    return start();
}
console.log(runRecursiveWrapperHelpers(10), runRecursiveWrapperHelpers(20));

const enum RecoveryToken { First = 2, Next = 8 }

function readRecoveryTokens(token: RecoveryToken): number {
    const supplied: RecoveryToken[] = [RecoveryToken.First];
    function recover(value: RecoveryToken, stops: RecoveryToken[] = []): number {
        stops.push(value);
        return stops.indexOf(value);
    }
    function parsePart(): number {
        return recover(token) + recover(token, undefined) + recover(token, [RecoveryToken.First]);
    }
    const result: number = parsePart() + recover(token, supplied);
    return 10 * result + supplied.length;
}
console.log(readRecoveryTokens(RecoveryToken.Next));

function readStringsWithDefault(text: string): number {
    function use(items: string[] = []): void {
        items.push(text);
        console.log(items.length, items[0]);
    }
    use();
    use();
    use(["supplied"]);
    return text.length;
}
console.log(readStringsWithDefault("input"));

function callShortWrapperFallback(prefix: string): number {
    type Callback<T> = (offset: T, text: string) => void;
    function wrap<T>(callback?: Callback<T>): Callback<T> {
        return callback
            ? (offset: T, text: string): void => { callback(offset, text); }
            : (offset: T): void => { console.log(prefix, offset); };
    }
    const present = wrap((offset: number, text: string): void => { console.log(text, offset); });
    const omitted = wrap<number>();
    present(1, "present");
    omitted(2, (console.log("argument evaluated"), "ignored"));
    return prefix.length;
}
console.log(callShortWrapperFallback("fallback"));

function callOmittedShortWrapper(value: number): number {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset); }
            : () => true;
    }
    const omitted = wrap();
    omitted((console.log("omitted argument", value), value));
    return value;
}
console.log(callOmittedShortWrapper(3));

function reportWithSurplusArguments(report: (index: number, token: unknown, extra: unknown) => void): void {
    report(3, null, false && (console.log("unexpected argument"), null));
    report(4, (console.log("before report"), null), void console.log("last argument"));
}
reportWithSurplusArguments((index: number): void => { console.log("reported", index); });

function callGenericWrapper(text: string): number {
    function wrap<T>(callback?: (value: T) => void): (value: T) => void {
        return callback
            ? (value: T): void => { callback(value); }
            : (value: T): void => { console.log("omitted generic", value); };
    }
    const report = wrap((value: string): void => { console.log(value); });
    const omitted = wrap<string>();
    function parsePart(value: string): number {
        report(value);
        omitted(value);
        return value.length;
    }
    return parsePart(text);
}
console.log(callGenericWrapper("visitor"));

function searchCapturedArray(value: number): number {
    const stops: number[] = [2, 4];
    function lookup(token: number): number { return search(token); }
    function search(token: number): number {
        const found: number = stops.indexOf(token);
        if (found >= 0) return found;
        stops.push(token);
        return lookup(token);
    }
    return 10 * lookup(value) + stops.length;
}
console.log(searchCapturedArray(7), searchCapturedArray(4));

function updateCapturedStrings(text: string): number {
    const values: string[] = [text];
    function append(): void { values.push("suffix"); }
    function last(): string { return values[values.length - 1]!; }
    append();
    console.log(last(), values.length);
    return values[0]!.length;
}
console.log(updateCapturedStrings("prefix"));

function updateMixedPath(key: string): number {
    const path: (string | number)[] = [];
    function enter(): number {
        path.push(key);
        path.push(0);
        return step();
    }
    function step(): number {
        return (path[path.length - 1] as number)++;
    }
    const first: number = enter();
    const second: number = step();
    console.log(typeof path[0], typeof path[1], path.length);
    path.pop();
    return 10 * first + second + path.length;
}
console.log(updateMixedPath("items"));

function updateMixedArrayProperties(): number {
    const path: (string | number)[] = ["item", "007"];
    path[3] = 42;
    path[-1] = "5";
    const previous: number = (path[1] as number)++;
    const missing: number = (path[2] as number)--;
    const named: number = ++(path[-1] as number);
    console.log(previous, missing !== missing, named, typeof path[2], path.length);
    return (path[1] as number)++;
}
console.log(updateMixedArrayProperties());

function updatePathWithIgnoredSupplier(key: string): number {
    const path: (string | number)[] = [key, 0];
    type Notice = (offset: number, supplier: () => (string | number)[]) => void;
    function wrap(callback?: Notice): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset, () => path.slice()); }
            : () => true;
    }
    const report = wrap((offset: number): void => { console.log(offset); });
    function enter(offset: number): number {
        report(offset);
        return (path[path.length - 1] as number)++;
    }
    enter(8);
    return enter(9);
}
console.log(updatePathWithIgnoredSupplier("items"));

type MixedVisitor = {
    name?: (value: string) => void;
    literal?: (value: number | boolean | null) => void;
};

function visitorArgument(value: number): number {
    if (value < 0) throw new Error("argument failed");
    return value;
}

function visitorDefaultOffset(): number {
    console.log("default offset");
    return 0;
}

function observeMixedVisitorField(key: string, visitor: MixedVisitor, offset: number = visitorDefaultOffset()): number {
    function wrap<T>(callback?: (value: T) => void): (value: T) => void {
        return callback ? (value: T): void => { callback(value); } : () => true;
    }
    const onName = wrap(visitor.name);
    const onLiteral = wrap(visitor.literal);
    function read(): number {
        onName(key);
        onLiteral((console.log("evaluate number"), 1));
        onLiteral(false);
        onLiteral((console.log("evaluate null"), null));
        try {
            onLiteral(visitorArgument(-1));
        } catch {
            console.log("argument threw");
        }
        return key.length;
    }
    wrap(visitor.literal)((console.log("inline omitted field"), true));
    return read() + offset;
}
console.log(observeMixedVisitorField("items", { name: (value: string): void => { console.log(value); } }));
console.log(observeMixedVisitorField("second", {
    name: (value: string): void => { console.log(value); },
    literal: undefined
}, 3));

function observeNamedVisitor(): number {
    const logNotice = (value: string): void => { console.log(value); };
    const notices: MixedVisitor = { name: logNotice };
    return observeMixedVisitorField("named", notices) + observeMixedVisitorField("reused", notices, 5);
}

console.log(observeNamedVisitor());

function visitorLabel(): string {
    console.log("first argument");
    return "shared";
}

function observeSharedVisitor(): number {
    return observeMixedVisitorField(visitorLabel(), sharedMixedNotices, visitorDefaultOffset());
}

try {
    observeSharedVisitor();
} catch {
    console.log("visitor is not initialized");
}

function observeDeclaredHandler(): number {
    return observeMixedVisitorField(visitorLabel(), { name: logSharedNotice }, visitorDefaultOffset());
}

try {
    observeDeclaredHandler();
} catch {
    console.log("handler is not initialized");
}
const logSharedNotice = (value: string): void => { console.log(value); };
const sharedMixedNotices: MixedVisitor = { name: logSharedNotice };
console.log(observeSharedVisitor(), observeSharedVisitor());
console.log(observeDeclaredHandler());
type SnapshotPath = (string | number)[];

let snapshotCalls = 0;
function markSnapshotCall(): number { return ++snapshotCalls; }

function observeSnapshots(key: string): void {
    const path: SnapshotPath = [key, 0];
    function wrap(callback?: (call: number, read: () => SnapshotPath) => void): () => void {
        return callback ? () => { callback(markSnapshotCall(), () => path.slice()); } : () => {};
    }
    const observe = wrap((call: number, read: () => SnapshotPath): void => {
        const first = read();
        first.push("extra");
        const second = read();
        console.log(call, snapshotCalls, first.length, second.length, typeof second[0], typeof second[1]);
    });
    observe();
    path.push(7);
    observe();
}

observeSnapshots("root");

function describePrimitive(value: unknown): string {
    if (Array.isArray(value)) return "array";
    return !value ? "empty " + typeof value : typeof value;
}

function observePrimitives(): void {
    function wrap(callback?: (value: unknown) => void): (value: any) => void {
        return callback ? (value: any): void => { callback(value); } : () => {};
    }
    const observe = wrap((value: unknown): void => {
        console.log(describePrimitive(value));
        if (value === null) console.log("null", value !== undefined);
        else if (undefined === value) console.log("undefined");
        else if ("number" !== typeof value) {
            if (typeof value === "string") {
                const entry = { text: value };
                console.log("string", entry.text.length);
            } else if (typeof value === "boolean") {
                const entry = { flag: value };
                console.log("boolean", entry.flag);
            } else console.log(typeof value);
        } else {
            const entry = { number: value };
            console.log("number", entry.number, 1 / entry.number);
        }
    });
    observe(-0);
    observe(Infinity);
    observe(NaN);
    observe("");
    observe("json");
    observe(false);
    observe(true);
    observe(null);
    observe(undefined);
}

observePrimitives();
console.log(describePrimitive("direct"), describePrimitive(null));

type TokenVisitor = {
    name?: (value: string, offset: number) => void;
    literal?: (value: unknown, offset: number) => void;
    otherName?: (value: string, offset: number) => void;
};

function tokenOffset(index: number): number {
    console.log("offset", index);
    if (index === 2) throw new Error("no offset");
    return index;
}

function visitTokens(index: number, visitor: TokenVisitor): void {
    function wrap<T>(callback?: (value: T, offset: number) => void): (value: T, offset: number) => void {
        return callback ? (value: T, offset: number): void => { callback(value, offset); } : (): void => {};
    }
    const name = wrap(visitor.name);
    const literal = wrap(visitor.literal);
    const otherName = wrap(visitor.otherName);
    const renamed = name;
    const values: string[] = [""];
    renamed(values[index], tokenOffset(index));
    literal(null, 1);
    literal(false, 2);
    literal(7, 3);
    otherName("other", 4);
}

function visitTokenLists(): number {
    const named = (value: string): void => { console.log(typeof value, value); };
    const visitor: TokenVisitor = {
        name: named,
        literal: (value: unknown, offset: number): void => {
            if (value === null) console.log("null", offset);
            else if (typeof value === "number") console.log(value, offset);
            else console.log(typeof value, offset);
        },
        otherName: named
    };
    visitTokens(0, visitor);
    visitTokens(1, visitor);
    visitTokens(0, { name: (value: string, offset: number): void => { console.log(value, offset); } });
    try {
        visitTokens(2, visitor);
    } catch {
        console.log("offset threw");
    }
    return 0;
}

visitTokenLists();

function visitDiagnostics(index: number, visitor: {
    separator?: (name: string) => void;
    error?: (code: number) => void;
    flag?: (value: boolean) => void;
}): void {
    function wrap<T>(callback?: (value: T) => void): (value: T) => void {
        return callback ? (value: T): void => { callback(value); } : (): void => {};
    }
    const separator = wrap(visitor.separator);
    const error = wrap(visitor.error);
    const flag = wrap(visitor.flag);
    const codes: number[] = [-0];
    separator(":");
    error(codes[index]);
    flag(false);
}

function reportDiagnostics(): void {
    const callbacks = {
        separator: (name: string): void => { console.log("separator", name); },
        error: (code: number): void => { console.log("error", typeof code, 1 / code); },
        flag: (value: boolean): void => { console.log("flag", typeof value, value); }
    };
    visitDiagnostics(0, callbacks);
    visitDiagnostics(1, callbacks);
}

reportDiagnostics();

type Veto = (level: number) => boolean | void;
function inspectGates(level: number, gates: { open?: Veto; close?: Veto }): void {
    function wrap(callback?: Veto): () => void {
        return callback ? (): void => {
            const result = callback(level);
            if (result === false) console.log("veto", level);
            if (result === true) console.log("allow", level);
        } : (): void => {};
    }
    const open = wrap(gates.open);
    const close = wrap(gates.close);
    open();
    close();
}

function reportGates(): void {
    const gates = {
        open: (level: number): void => {
            console.log("observe", level);
            if (level === 0) return;
            console.log("fallthrough");
        },
        close: (level: number): boolean => level > 0
    };
    inspectGates(0, gates);
    inspectGates(1, gates);
}

reportGates();

function invokeCounterVisitor(visitor: { onValue?: (value: number) => void }): void {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback ? (value: number): void => { callback(value); } : (): void => {};
    }
    const onValue = wrap(visitor.onValue);
    onValue(2);
    onValue(3);
}

function countVisitValues(start: number): number {
    let total = start;
    const visitor = {
        onValue: (value: number): void => {
            console.log("visit", total);
            total += value;
            if (value === 3) throw new Error("after update");
        }
    };
    total += 10;
    try { invokeCounterVisitor(visitor); }
    catch { console.log("visit threw", total); }
    return total;
}

console.log(countVisitValues(1), countVisitValues(5));

function visitRange(visitor: { enter?: (offset: number) => void; leave?: (offset: number) => void }): void {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback ? (offset: number): void => { callback(offset); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    const leave = wrap(visitor.leave);
    enter(2);
    leave(7);
}

function accumulateRange(minimum: number): number {
    let last = minimum + 1;
    let seen = false;
    console.log("before visit", last);
    for (let pass = 0; pass < 2; pass++) {
        visitRange({
            enter: (offset: number): void => {
                last += offset;
                seen = offset >= minimum;
            },
            leave: (offset: number): void => {
                last += seen ? offset : -offset;
            }
        });
    }
    return last;
}

console.log(accumulateRange(0), accumulateRange(4));

interface RangeMark { offset: number }

function readRangeMark(start: number): number {
    let mark: RangeMark | undefined = start > 0 ? { offset: start } : undefined;
    let total = 0;
    visitRange({
        enter: (offset: number): void => {
            if (start >= 0) mark = { offset: start + offset };
            else mark = undefined;
        },
        leave: (offset: number): void => {
            if (mark) {
                total = mark.offset + offset;
                if (total > 10) mark = undefined;
            }
        }
    });
    return mark ? total + mark.offset : total - 1;
}

console.log(readRangeMark(1), readRangeMark(4), readRangeMark(-1), readRangeMark(1));

function readRangeMarkWithHelper(start: number): number {
    let mark: RangeMark | undefined = undefined;
    let total = 0;
    function setMark(offset: number): void {
        total += offset;
        if (total >= 0) mark = { offset: total };
        else mark = undefined;
    }
    setMark(start);
    visitRange({
        enter: (offset: number): void => { setMark(offset); },
        leave: (offset: number): void => {
            setMark(mark ? offset : -offset);
            total += 1;
        }
    });
    setMark(1);
    return total;
}

console.log(readRangeMarkWithHelper(1), readRangeMarkWithHelper(-6), readRangeMarkWithHelper(1));

function reuseRangeMark(start: number): number {
    const reusable: RangeMark = { offset: start };
    let mark: RangeMark | undefined = undefined;
    function setMark(offset: number): void {
        reusable.offset = offset;
        mark = reusable;
    }
    let seen = -1;
    visitRange({
        enter: (offset: number): void => { setMark(start + offset); },
        leave: (offset: number): void => {
            const saved = mark;
            setMark(start + offset);
            mark = undefined;
            if (saved) seen = saved.offset;
        }
    });
    return seen;
}

console.log(reuseRangeMark(1), reuseRangeMark(4), reuseRangeMark(1));

function collectVisitPath(label: string): (number | string)[] {
    const path: (number | string)[] = [];
    visitRange({
        enter: (offset: number): void => {
            path.push(label);
            path.push(offset);
        },
        leave: (offset: number): void => {
            path[path.length - 1] = offset;
        }
    });
    path.push("done");
    return path;
}

for (const segment of collectVisitPath("path")) {
    if (typeof segment === "number") console.log("offset", segment);
    else console.log(segment);
}

interface VisitEntry { weight: number; parent?: VisitEntry; children?: VisitEntry[] }

function invokeTreeVisitor(visitor: { enter?: (value: number) => void; leave?: (value: number) => void }): void {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback ? (value: number): void => { callback(value); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    const leave = wrap(visitor.leave);
    enter(2);
    enter(3);
    leave(0);
    leave(0);
}

function buildVisitedTree(weight: number): number {
    let cursor: VisitEntry = { weight, children: [] };
    const root = cursor;
    invokeTreeVisitor({
        enter: (value: number): void => {
            const child: VisitEntry = { weight: value, parent: cursor, children: [] };
            cursor.children!.push(child);
            cursor = child;
        },
        leave: (): void => { cursor = cursor.parent!; }
    });
    const first = root.children![0];
    let parent: VisitEntry | undefined = root;
    parent = first.parent;
    console.log(cursor === root, parent === root, first.children![0].weight);
    return root.weight + first.weight;
}

console.log(buildVisitedTree(1), buildVisitedTree(10));

function buildVisitedTreeWithHelper(weight: number): number {
    let cursor: VisitEntry = { weight, children: [] };
    const root = cursor;
    function append(value: number): VisitEntry {
        const child: VisitEntry = { weight: value, parent: cursor, children: [] };
        cursor.children!.push(child);
        return child;
    }
    const seed = append(weight + 10);
    invokeTreeVisitor({
        enter: (value: number): void => { cursor = append(value); },
        leave: (): void => { cursor = cursor.parent!; }
    });
    const branch = root.children![1];
    console.log(root.children![0] === seed, cursor === root, branch.children![0].weight);
    return seed.weight + branch.weight;
}

console.log(buildVisitedTreeWithHelper(1), buildVisitedTreeWithHelper(10));

interface VisitorDiagnostic { code: number; offset: number }

function visitDiagnosticEntries(visitor: { onError?: (code: number, offset: number) => void }): void {
    function wrap(callback?: (code: number, offset: number) => void): (code: number, offset: number) => void {
        return callback ? (code: number, offset: number): void => { callback(code, offset); } : () => {};
    }
    const error = wrap(visitor.onError);
    error(4, 7);
    error(6, 12);
}

function collectDiagnostics(): void {
    const diagnostics: VisitorDiagnostic[] = [];
    visitDiagnosticEntries({
        onError: (code: number, offset: number): void => { diagnostics.push({ code, offset }); }
    });
    console.log(diagnostics.length, diagnostics[0].code, diagnostics[1].offset);
}

function appendOnlyDiagnostics(): void {
    const diagnostics: VisitorDiagnostic[] = [];
    visitDiagnosticEntries({
        onError: (code: number, offset: number): void => {
            diagnostics.push({ code, offset });
            console.log("diagnostic", code, offset);
        }
    });
}

collectDiagnostics();
appendOnlyDiagnostics();
collectDiagnostics();

function collectDefaultDiagnostics(diagnostics: VisitorDiagnostic[] = []): void {
    visitDiagnosticEntries({
        onError: (code: number, offset: number): void => { diagnostics.push({ code, offset }); }
    });
    console.log("diagnostics", diagnostics.length);
}

function defaultDiagnosticArgument(): number {
    console.log("evaluate default argument");
    return 0;
}

collectDefaultDiagnostics();
collectDefaultDiagnostics(undefined);
collectDefaultDiagnostics(void defaultDiagnosticArgument());
collectDefaultDiagnostics([{ code: 8, offset: 18 }]);
const callerDiagnostics: VisitorDiagnostic[] = [{ code: 9, offset: 20 }];
collectDefaultDiagnostics(callerDiagnostics);
collectDefaultDiagnostics(callerDiagnostics);
console.log(callerDiagnostics.length, callerDiagnostics[0].code, callerDiagnostics[4].offset);

interface PayloadTreeNode {
    value?: unknown;
    parent?: PayloadTreeNode;
    children?: PayloadTreeNode[];
}

function visitPayloads(visitor: { literal?: (value: unknown) => void }): void {
    function wrap(callback?: (value: unknown) => void): (value: any) => void {
        return callback ? (value: any): void => { callback(value); } : () => {};
    }
    const literal = wrap(visitor.literal);
    literal(0);
    literal(false);
    literal(null);
    literal("");
    literal("text");
    literal(-0);
    literal(NaN);
}

function hasPrimitiveChild(root: PayloadTreeNode, path: (number | string)[]): boolean {
    for (const segment of path) {
        if (typeof segment === "string") return false;
        else {
            const index = <number>segment;
            if (index < 0 || index >= root.children!.length) return false;
            return root.children![index] !== undefined;
        }
    }
    return false;
}

function collectPayloads(): void {
    let current: PayloadTreeNode = { children: [] };
    const root = current;
    current.children!.push({ parent: current });
    current.children!.push({ value: null, parent: current });
    current.children!.push({ value: "property", parent: current });
    visitPayloads({
        literal: (value: unknown): void => { current.children!.push({ value, parent: current }); }
    });
    const payloads: (number | string)[] = [];
    const alias = payloads;
    for (let index = 0; index < root.children!.length; index++) {
        const entry = root.children![index];
        console.log(typeof entry.value, entry.value === null, entry.value === undefined);
        console.log(entry.value === 0, "text" === entry.value, entry.value !== false, entry.value === entry.value);
        if (entry.value) console.log("present value");
        const saved = entry.value;
        // @ts-expect-error The source can carry any primitive, including null or false.
        alias.push(saved);
        const single: (number | string)[] = [];
        // @ts-expect-error Exercise lookup with the original primitive key.
        single.push(saved);
        console.log(hasPrimitiveChild(root, single));
    }
    const copied = payloads.slice();
    for (const value of copied) {
        console.log(typeof value, value === null);
        if (typeof value === "boolean") console.log(value);
        if (typeof value === "string") console.log(value);
        if (typeof value === "number") console.log(value);
    }
    const originalNull = copied[1];
    console.log("widened indexed read", originalNull === null, copied[1] === null, copied[0] === undefined);
    console.log(typeof copied[1], ++(copied[1] as number), typeof copied[1]);
}

collectPayloads();

function writeVisitorPayloads(): number {
    const entry: { value?: unknown } = { value: "initial" };
    let writes = 0;
    function save(value: unknown): void {
        entry.value = value;
        writes += 1;
    }
    save(undefined);
    console.log(entry.value === undefined);
    visitPayloads({
        literal: (value: unknown): void => {
            save(value);
            const saved = entry.value;
            if (typeof saved === "number") console.log(saved + 1);
            else if (typeof saved === "boolean") console.log(saved);
            else if (typeof saved === "string") console.log(saved.length);
            else console.log(saved === null);
        }
    });
    return writes;
}

console.log(writeVisitorPayloads());

function scoreMixedPath(path: (number | string | undefined)[]): number {
    let score = 0;
    for (let segment of path) {
        console.log(typeof segment, segment === undefined);
        score += typeof segment === "string" ? segment.length : segment!;
    }
    return score;
}

console.log(scoreMixedPath(["items", 2, "name"]), scoreMixedPath([]));
console.log(scoreMixedPath([, "key", undefined]));

function walkGrowingMixedPath(): number {
    const path: (number | string)[] = ["x", 3];
    let score = 0;
    for (const segment of path) {
        if (typeof segment === "string") {
            score += segment.length;
            path.push(5);
        } else {
            score += segment;
        }
    }
    return score;
}

console.log(walkGrowingMixedPath());

function buildMixedPath(depth: number): (number | string)[] {
    if (depth === 0) return [];
    const path = buildMixedPath(depth - 1);
    path.push("level");
    path.push(depth);
    return path;
}

function buildEvenPath(depth: number): (number | string)[] {
    if (depth === 0) return [];
    const path = buildOddPath(depth - 1);
    path.push(depth);
    return path;
}

function buildOddPath(depth: number): (number | string)[] {
    const path = buildEvenPath(depth - 1);
    path.push("odd");
    return path;
}

console.log(scoreMixedPath(buildMixedPath(3)), scoreMixedPath(buildEvenPath(4)), buildMixedPath(0).length);
