export {};

function make(base: number): (value: number) => number {
    return value => {
        base += value;
        return base;
    };
}

const callback = make(7);
console.log(callback(1), callback(2));

function wrapResult(action: () => void): () => void {
    return () => action();
}
console.log(wrapResult(() => 17)());

function replaceNotice(action: (value: number) => void): (value: number) => void {
    const wrapped = (value: number): void => { action(value); };
    action = (value: number): void => { console.log("replacement", value); };
    return wrapped;
}
const replaced = replaceNotice((value: number): void => { console.log("original", value); });
replaced(2);

function escapedNotice(value: number): void { console.log("escaped", value); }
function wrapEscaped(action: (value: number) => void): (value: number) => void {
    return (value: number): void => { action(value); };
}
const notices = [escapedNotice];
wrapEscaped(escapedNotice)(3);
notices[0](4);

function chooseResult(callback?: () => void): () => void {
    return callback ? (): void => { callback(); } : (): number => 42;
}
console.log(chooseResult()());

function chooseIdentity(callback?: () => void): () => void {
    return callback ? (): void => { callback(); } : (): void => {};
}
const same = chooseIdentity();
console.log(same === chooseIdentity());

function chooseCounter(base: number, callback?: (value: number) => number): (value: number) => number {
    return callback
        ? (value: number): number => callback(value + base)
        : (value: number): number => { base += value; return base; };
}
const counter = chooseCounter(1);
console.log(counter(2), counter(3), chooseCounter(1, (value: number): number => value * 10)(2));

function observedNotice(callback?: () => void): () => void {
    return callback ? () => true && callback() : () => 8;
}
console.log(observedNotice(() => 17)(), observedNotice()());

function outerCapture(): void {
    let offset = 1;
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback
            ? (value: number): void => { callback(value + offset); }
            : (value: number): void => { console.log("outer alternate", value + offset); };
    }
    const absent = wrap();
    const present = wrap((value: number): void => { console.log("outer callback", value); });
    const observers = [(): number => offset];
    offset = 7;
    absent(4);
    present(4);
    console.log(observers[0]());
}
outerCapture();

function liveReaderWithAbsentCallback(offset: number): void {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback
            ? (value: number): void => { callback(value + offset); }
            : (value: number): void => { console.log("absent callback", value); };
    }
    const absent = wrap();
    const readers = [(): number => offset];
    absent(4);
    console.log(readers[0]());
}
liveReaderWithAbsentCallback(19);

type Hooks = { onItem?: (value: number) => void };
function invokeHooks(value: number, hooks: Hooks): number {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback ? (item: number): void => { callback(item); } : (_item: number): void => {};
    }
    const item = wrap(hooks.onItem);
    item(value);
    return value;
}
const hooks: Hooks = { onItem: (value: number): void => { console.log("before", value); } };
const alias = hooks;
alias.onItem = (value: number): void => { console.log("after", value); };
console.log(invokeHooks(1, hooks), invokeHooks(2, {}));
function observeConsumedSupplier(text: string): number {
    type Notice = (offset: number, path: () => string[]) => void;
    const path: string[] = [text];
    function wrap(callback?: Notice): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset, () => path.slice()); }
            : (_offset: number): void => {};
    }
    const report = wrap((offset: number, supplied: () => string[]): void => {
        console.log(offset, supplied()[0]);
    });
    report(text.length);
    return text.length;
}
console.log(observeConsumedSupplier("kept"));

function observeArguments(text: string): number {
    type Notice = (offset: number, path: () => number) => void;
    const length: number = text.length;
    function wrap(callback?: Notice): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset, () => length + 1); }
            : (_offset: number): void => {};
    }
    const report = wrap(function (offset: number): void {
        console.log(offset, arguments.length, arguments[1]());
    });
    report(length);
    return length;
}
console.log(observeArguments("kept"));

function observeHiddenResult(value: number): number {
    type Callback = (value: number) => boolean | void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback ? (value: number): void => {
            let result: boolean | void = callback(value);
            console.log(result === false);
        } : (_value: number): void => {};
    }
    const hidden: (input: number) => void = (input: number) => input > 0 ? false : input;
    const report = wrap(hidden);
    report(value);
    report(-value);
    return value;
}
console.log(observeHiddenResult(8));

function observeWrapperHelperBeforeInitialization(value: number): number {
    type Callback = (value: number) => void;
    function wrap(callback?: Callback): (value: number) => void {
        return callback
            ? (input: number): void => { callback(input); }
            : (_input: number): void => {};
    }
    function read(input: number): number {
        report(input);
        return input;
    }
    try {
        read(value);
    } catch {
        console.log("wrapper unavailable");
    }
    const report = wrap((input: number): void => { console.log("report", input); });
    return read(value);
}
console.log(observeWrapperHelperBeforeInitialization(10));

function observeRecursiveHelperBeforeInitialization(value: number): number {
    function read(remaining: number): number { return walk(remaining); }
    function walk(remaining: number): number {
        return remaining === 0 ? later : read(remaining - 1);
    }
    try {
        read(2);
    } catch {
        console.log("recursive binding unavailable");
    }
    const later: number = value;
    return read(2);
}
console.log(observeRecursiveHelperBeforeInitialization(18));

function observeDynamicArrayDefault(value: number): number {
    function choose(items: number[] = []): number {
        return items === null ? value : items.length;
    }
    return choose(null as any) + choose();
}
console.log(observeDynamicArrayDefault(11));

function observeShortWrapperArity(value: number): number {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback
            ? (offset: number): void => { callback(offset); }
            : (): void => { console.log("short fallback"); };
    }
    const report = wrap();
    console.log(report.length);
    report(value);
    return value;
}
console.log(observeShortWrapperArity(12));

function callGenericWrapperWithMixedTypes(text: string, amount: number): number {
    function wrap<T>(callback?: () => void): (value: T) => void {
        return callback
            ? (value: T): void => { callback(); console.log(value); }
            : (value: T): void => { console.log("omitted", value); };
    }
    const numberReport = wrap<number>((): void => { console.log("supplied"); });
    const textReport = wrap<string>();
    numberReport(amount);
    textReport(text);
    return amount;
}
console.log(callGenericWrapperWithMixedTypes("mixed", 7));

function readCapturedArrayBeforeInitialization(value: number): number {
    function read(): number { return values.length; }
    try {
        read();
    } catch {
        console.log("array unavailable");
    }
    const values: number[] = [value];
    return read();
}
console.log(readCapturedArrayBeforeInitialization(10));

function escapeCapturedArrayReader(value: number): () => number {
    const values: number[] = [value];
    function read(): number { return values[0]!; }
    console.log(read());
    return (): number => values.length;
}
const escapedArrayReader = escapeCapturedArrayReader(13);
console.log(escapedArrayReader());

function observeMixedArrayPop(): number {
    const path: (string | number)[] = [1, "end"];
    const removed: string | number | undefined = path.pop();
    console.log(removed);
    return path.length;
}
console.log(observeMixedArrayPop());

function keepLivePathReader(key: string): () => number {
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
    return (): number => path.length;
}
const readLivePath = keepLivePathReader("items");
console.log(readLivePath());

function observeOmittedFieldResult(key: string, visitor: {
    name?: (value: string) => boolean;
    literal?: (value: number) => boolean;
}): number {
    function wrap<T>(callback?: (value: T) => boolean): (value: T) => boolean {
        return callback ? (value: T): boolean => callback(value) : () => true;
    }
    const onName = wrap(visitor.name);
    const onLiteral = wrap(visitor.literal);
    console.log(onName(key), onLiteral(7));
    return key.length;
}
console.log(observeOmittedFieldResult("observed", { name: (value: string): boolean => value === "other" }));

function visitThroughMutableRecord(key: string, visitor: { name?: (name: string) => void }): number {
    function wrap(callback?: (name: string) => void): (name: string) => void {
        return callback ? (name: string): void => { callback(name); } : () => true;
    }
    const report = wrap(visitor.name);
    report(key);
    return key.length;
}

function replaceVisitorCallback(): number {
    const notices = { name: (value: string): void => { console.log("first", value); } };
    const first = visitThroughMutableRecord("before", notices);
    notices.name = (value: string): void => { console.log("second", value); };
    return first + visitThroughMutableRecord("after", notices);
}

console.log(replaceVisitorCallback());

const originalVisitorCallback = (value: string): void => { console.log("original", value); };
const mutableVisitor = { name: originalVisitorCallback };
function reportWithMutableVisitor(key: string): number {
    return visitThroughMutableRecord(key, mutableVisitor);
}
console.log(reportWithMutableVisitor("before"));
mutableVisitor.name = (value: string): void => { console.log("replacement", value); };
console.log(reportWithMutableVisitor("after"));
type RetainedSnapshot = (number | string)[];
function retainSnapshot(): number {
    const path: RetainedSnapshot = ["root", 0];
    const saved: { read?: () => RetainedSnapshot } = {};
    function wrap(callback?: (read: () => RetainedSnapshot) => void): () => void {
        return callback ? () => { callback(() => path.slice()); } : () => {};
    }
    const capture = wrap((read: () => RetainedSnapshot): void => { saved.read = read; });
    capture();
    path.push(9);
    return saved.read ? saved.read().length : 0;
}
console.log(retainSnapshot());

function observeObjectThroughCallback(): void {
    function wrap(callback?: (value: unknown) => void): (value: any) => void {
        return callback ? (value: any): void => { callback(value); } : () => {};
    }
    const observe = wrap((value: unknown): void => {
        if (typeof value === "number") console.log(value + 1);
        else console.log(typeof value);
    });
    observe(2);
    observe(null);
    observe({ value: 9 });
}

observeObjectThroughCallback();

function visitUnmatchedTokens(includeExtra: boolean, visitor: {
    name?: (value: any) => void;
    extraName?: (value: any) => void;
    literal?: (value: number) => void;
}): void {
    function wrap<T>(callback?: (value: T) => void): (value: T) => void {
        return callback ? (value: T): void => { callback(value); } : (): void => {};
    }
    const name = wrap(visitor.name);
    const extraName = wrap(visitor.extraName);
    const literal = wrap(visitor.literal);
    name("a");
    if (includeExtra) extraName(false);
    literal(7);
}
const printUnmatchedName = (name: string): void => { console.log(typeof name, name); };
const unmatchedTokens = {
    name: printUnmatchedName,
    extraName: printUnmatchedName,
    literal: (value: number): void => { console.log(typeof value); }
};
visitUnmatchedTokens(false, unmatchedTokens);
visitUnmatchedTokens(true, unmatchedTokens);

function invokeEscapingCounterVisitor(visitor: { onValue?: (value: number) => void }): void {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback ? (value: number): void => { callback(value); } : (): void => {};
    }
    const onValue = wrap(visitor.onValue);
    onValue(3);
}

function makeEscapingCounter(start: number): () => number {
    let total = start;
    invokeEscapingCounterVisitor({
        onValue: (value: number): void => { total += value; }
    });
    return (): number => ++total;
}

const countLater = makeEscapingCounter(2);
console.log(countLater(), countLater());

interface EscapedCursor { weight: number; parent?: EscapedCursor }

function openEscapingCursor(): { advance: () => void; read: () => number } {
    let cursor: EscapedCursor = { weight: 1 };
    return {
        advance: (): void => { cursor = { weight: cursor.weight + 1, parent: cursor }; },
        read: (): number => cursor.weight
    };
}

const escapingCursor = openEscapingCursor();
escapingCursor.advance();
console.log(escapingCursor.read());

function callVisitorBeforeCursorInitialization(): void {
    const early = { read: (): number => cursor.weight };
    try { early.read(); }
    catch { console.log("cursor is uninitialized"); }
    let cursor: EscapedCursor = { weight: 1 };
    cursor = { weight: 2, parent: cursor };
    console.log(early.read());
}

callVisitorBeforeCursorInitialization();

function observeOtherGuard(): void {
    function wrap(callback?: (guard: unknown, value: unknown) => void): (guard: any, value: any) => void {
        return callback ? (guard: any, value: any): void => { callback(guard, value); } : () => {};
    }
    const inspect = wrap((guard: unknown, value: unknown): void => {
        if (typeof guard === "number") {
            const entry = { value };
            console.log(typeof entry.value, entry.value);
        }
    });
    inspect(1, "text");
    inspect(false, 3);
}

observeOtherGuard();

function runCursorVisitor(visitor: { enter?: (value: number) => void }): void {
    function wrap(callback?: (value: number) => void): (value: number) => void {
        return callback ? (value: number): void => { callback(value); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    enter(2);
}

function visitorWithExtraCaller(): { advance: () => void } {
    let cursor: EscapedCursor = { weight: 1 };
    function advance(weight: number): void { cursor = { weight, parent: cursor }; }
    runCursorVisitor({ enter: (value: number): void => { advance(value); } });
    return { advance: (): void => { advance(cursor.weight + 3); console.log(cursor.weight); } };
}

visitorWithExtraCaller().advance();

function visitorBeforeHelperInitialization(): void {
    let cursor: EscapedCursor = { weight: 1 };
    const visitor = { enter: (value: number): void => { advance(value); } };
    try { runCursorVisitor(visitor); }
    catch { console.log("visitor helper is uninitialized"); }
    const advance = (weight: number): void => { cursor = { weight, parent: cursor }; };
    runCursorVisitor(visitor);
    console.log(cursor.weight);
}

visitorBeforeHelperInitialization();

function inspectOpenValue(value: unknown): string {
    if (Array.isArray(value)) return "array";
    return value ? typeof value : "empty " + typeof value;
}

function observeOpenInspection(): void {
    function wrap(callback?: (value: unknown) => void): (value: any) => void {
        return callback ? (value: any): void => { callback(value); } : () => {};
    }
    const observe = wrap((value: unknown): void => { console.log(inspectOpenValue(value)); });
    observe("text");
    observe(false);
}

observeOpenInspection();
console.log(inspectOpenValue([1, 2]));

function visitLateDiagnostics(visitor: { onError?: (code: number) => void }): void {
    function wrap(callback?: (code: number) => void): (code: number) => void {
        return callback ? (code: number): void => { callback(code); } : () => {};
    }
    wrap(visitor.onError)(4);
}

function collectLateDiagnostics(): void {
    const visitor = { onError: (code: number): void => { diagnostics.push({ code }); } };
    const diagnostics: { code: number }[] = [];
    visitLateDiagnostics(visitor);
    console.log(diagnostics.length, diagnostics[0].code);
}

collectLateDiagnostics();

function collectMissingDiagnostics(diagnostics: { code: number }[] = []): void {
    visitLateDiagnostics({ onError: (code: number): void => { diagnostics.push({ code }); } });
    console.log(diagnostics.length);
}

collectMissingDiagnostics();
try { collectMissingDiagnostics(null as unknown as { code: number }[]); }
catch { console.log("null diagnostics"); }

interface OpenPayloadNode { value?: unknown; parent?: OpenPayloadNode; children?: OpenPayloadNode[] }

function visitOpenPayloads(visitor: { literal?: (value: unknown) => void }): void {
    function wrap(callback?: (value: unknown) => void): (value: any) => void {
        return callback ? (value: any): void => { callback(value); } : () => {};
    }
    const literal = wrap(visitor.literal);
    literal(1);
    literal("text");
    literal({ code: 4 });
}

function collectOpenPayloads(): void {
    let current: OpenPayloadNode = { children: [] };
    visitOpenPayloads({
        literal: (value: unknown): void => { current.children!.push({ value, parent: current }); }
    });
    const object = current.children![2].value;
    console.log(typeof object, (object as { code: number }).code);
}

collectOpenPayloads();
