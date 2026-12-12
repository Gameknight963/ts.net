export {};

function checkedText(labelText: string) {
    const width: number = labelText.length;
    return { code(index: number): number { return labelText.charCodeAt(index) + width; } };
}

function delayedText(labelText: string, check: boolean) {
    const width: number = check ? labelText.length : 0;
    return {
        size(): number { return width; },
        code(): number { return labelText.charCodeAt(0) + width; },
    };
}

function mutableText(labelText: string) {
    const width: number = labelText.length;
    return {
        update(next: string): void { labelText = next; },
        code(): number { return labelText.charCodeAt(0) + width; },
    };
}

const labels: string[] = ["label"];
console.log(checkedText(labels[0]).code(1));
try { checkedText(labels[1]); }
catch { console.log("checked at creation"); }

const delayed = delayedText(labels[1], false);
console.log(delayed.size());
try { delayed.code(); }
catch { console.log("checked at use"); }

const mutable = mutableText(labels[0]);
mutable.update("next");
console.log(mutable.code());
mutable.update(labels[1]);
try { mutable.code(); }
catch { console.log("checked after assignment"); }

function numericState(input: string) {
    const inputLength: number = input.length;
    let position: number = 0, previous: number = 0;
    let maybePosition: number = 0, maybePrevious: number = 0;
    let ratio: number = -0;
    return {
        step(skip: boolean) {
            if (skip) return;
            previous = position;
            position++;
        },
        resetPosition(value: number): void { position = value; },
        set(value: number): void { maybePosition = value; maybePrevious = maybePosition; },
        snapshot(): number { return inputLength + position * 10 + previous; },
        missing(): boolean { return maybePrevious === undefined; },
        reciprocal(): number { return 1 / ratio; },
        invalidate(): void { ratio = 0 / 0; },
    };
}

const numbers: number[] = [5];
const state = numericState("sample");
state.step(true);
state.step(false);
state.step(false);
console.log(state.snapshot(), state.reciprocal());
state.set(numbers[0]);
console.log(state.missing());
state.set(numbers[1]);
console.log(state.missing());
state.invalidate();
console.log(state.reciprocal());

function edit(initial: string, suffix: string = "?") {
    let source: string = initial;
    const editor = {
        append(text: string = "z") {
            source += text;
            return editor;
        },
        read: (): string => source + suffix,
    };
    return editor;
}

function reverse(initial: string, suffix: string) {
    let source: string = initial;
    const editor = {
        append: (text: string) => {
            source = text + source;
            return editor;
        },
        read(): string { return suffix + source; },
    };
    return editor;
}

function work(): boolean {
    const first = edit("a", "!");
    const second = edit("b");
    const alias = first.append("x");
    console.log(alias === first);
    console.log(alias.read());
    first.append("y").append();
    console.log(alias.read());
    console.log(second.read());
    return first !== second;
}

function argument(value: string): string {
    console.log(value);
    return value;
}

function label(value: string = argument("!start")): string {
    return value.slice(1);
}

function count(initial: number = 2) {
    let value: number = initial;
    const counter = {
        add(amount: number = 1) {
            value += amount;
            return counter;
        },
        read(): number { return value; },
    };
    return counter;
}

console.log(work());
const shared = reverse(argument("a"), argument("!"));
console.log(shared.append(argument("x")).append(argument("y")).read());
console.log(count().add().add(3).read());
console.log(label(), label(undefined), label("!end"));
console.log(label(void argument("side effect")));

function createCounter(initial: number) {
    let total: number = initial;
    return {
        add(amount: number): void { total += amount; },
        read(): number { return total; },
    };
}

const counterA = createCounter(40);
const counterB = createCounter(100);
const counterAlias = counterA;
counterAlias.add(2);
console.log(counterA.read(), counterB.read(), counterA === counterAlias, counterA === counterB);

function measureText(): number {
    const meter = makeMeter(argument("meter"));
    meter.append(argument(" test"));
    return meter.read();
}

try { console.log(measureText()); }
catch { console.log("meter unavailable"); }
const makeMeter = (initial: string) => {
    let size: number = argument(initial).length;
    return {
        append(text: string): void { size += text.length; },
        read(): number { return size; },
    };
};
console.log(measureText());

const makeByteCounter = (initial: number) => {
    let total: number = initial, reads: number = 0;
    return {
        add(bytes: Uint8Array, index: number): void {
            total += bytes[index];
            reads++;
        },
        read(): number { return total + reads; },
    };
};
const bytes = new Uint8Array([9, 16]);
const byteCounter = makeByteCounter(1);
const otherCounter = makeByteCounter(20);
byteCounter.add(bytes, 0);
byteCounter.add(bytes, 1);
console.log(byteCounter.read(), otherCounter.read());
otherCounter.add(new Uint8Array(0), 0);
console.log(otherCounter.read());

function namedCounter(value: number) {
    function add(amount: number): void { value += amount; }
    function read(): number { return value; }
    return { add, current: read };
}

function namedEditor(initial: string) {
    let text: string = initial;
    const append = (part: string): void => { text += part; };
    function read(): string { return text; }
    const editor = { append, read };
    return editor;
}

const namedA = namedCounter(2), namedB = namedCounter(30);
namedA.add(5);
namedB.add(3);
console.log(namedA.current(), namedB.current());
const namedText = namedEditor("start");
namedText.append(" end");
console.log(namedText.read());

function makeCursor(start: number) {
    let position: number = start;
    function move(delta: number): number {
        position += delta;
        return position;
    }
    function advance(delta: number = 1): number { return move(delta); }
    function twice(delta: number): number {
        advance();
        return advance(delta);
    }
    return { advance, twice, read: (): number => position };
}

const left = makeCursor(5), right = makeCursor(20);
console.log(left.twice(2), right.advance(3), left.read(), right.read());
console.log(left.advance(-1), left.read(), right.read());

function chooseStep(up: boolean) {
    let position: number = 0;
    function forward(delta: number): number { position += delta; return position; }
    function backward(delta: number): number { position -= delta; return position; }
    return {
        step: ++position === 1 && up ? forward : backward,
        forceForward: ++position === 2 ? forward : backward,
        read: (): number => position,
    };
}

const positive = chooseStep(true), negative = chooseStep(false);
console.log(positive.read(), negative.read());
console.log(positive.step(argument("left").length), negative.step(argument("right").length));
console.log(positive.forceForward(1), negative.forceForward(1), positive.step(1));

function readCursor(start: number): number {
    let cursor = makeCursor(start), steps: number = 3;
    const alias = cursor;
    while (steps-- > 0) cursor.advance();
    return alias.read();
}

console.log(readCursor(10));

function advanceTogether(start: number): number {
    let first = makeCursor(start);
    const second = makeCursor(start + 10);
    function advanceBoth(): number {
        return first.advance() + second.advance(2);
    }
    function readFirst(): number {
        return first.read();
    }
    return advanceBoth() + readFirst() + second.read() + advanceBoth();
}
console.log(advanceTogether(1), advanceTogether(4));

function advanceWith(options: { start: number, step: number }): number {
    const cursor = makeCursor(options.start);
    function advance(): number {
        return cursor.advance(options.step);
    }
    advance();
    return advance() + cursor.read();
}
console.log(advanceWith({ start: 1, step: 2 }), advanceWith({ start: 5, step: 3 }));

function makePathMatcher(key: string, offset: number, allowPrefix: boolean) {
    const path: (string | number)[] = [key, offset];

    function matchesPrefix(pattern: (string | number)[]): boolean {
        if (pattern.length > path.length) return false;
        for (let i = 0; i < pattern.length; i++) {
            if (pattern[i] !== "*" && pattern[i] !== path[i]) return false;
        }
        return true;
    }

    function matchesExact(pattern: (string | number)[]): boolean {
        return pattern.length === path.length && matchesPrefix(pattern);
    }

    return {
        segments: path,
        matches: allowPrefix ? matchesPrefix : matchesExact,
        matchesSelf: (): boolean => matchesExact(path),
    };
}

const exactMatcher = makePathMatcher("items", 3, false);
const prefixMatcher = makePathMatcher("items", 4, true);
console.log(exactMatcher.matches(["items", 3]), prefixMatcher.matches(["items"]));
console.log(exactMatcher.matches(["items"]), prefixMatcher.matches(["items", 3]));
console.log(exactMatcher.matches(["items", "*"]), prefixMatcher.matches([]), exactMatcher.matchesSelf());
const exposedSegments = exactMatcher.segments;
exposedSegments[1] = 9;
console.log(exactMatcher.matches(["items", 9]), prefixMatcher.matches(["items", 9]));
prefixMatcher.segments[0] = "other";
console.log(prefixMatcher.matches(["other"]), exactMatcher.matches(["items"]), exactMatcher.segments.length);

function visitCoordinates(visitor: { value?: (offset: number) => void }): void {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback ? (offset: number): void => { callback(offset); } : (): void => {};
    }
    const value = wrap(visitor.value);
    value(2);
    value(5);
}

function visitAndMatch(key: string) {
    const coordinates: (number | string)[] = [key];
    visitCoordinates({
        value: (offset: number): void => { coordinates.push(offset); },
    });
    return {
        path: coordinates,
        matches: (pattern: (number | string)[]): boolean => {
            return pattern.length === coordinates.length &&
                pattern[0] === coordinates[0] && pattern[1] === coordinates[1] && pattern[2] === coordinates[2];
        },
    };
}

const visited = visitAndMatch("entry");
console.log(visited.matches(["entry", 2, 5]), visited.path.length);
visited.path[2] = 8;
console.log(visited.matches(["entry", 2, 8]), visited.matches(["entry", 2, 5]));

interface PreviousEntry { offset: number; parent?: PreviousEntry }

function makeRecordSnapshot(offset: number) {
    let previous: PreviousEntry | undefined = offset >= 0 ? { offset, parent: undefined } : undefined;
    return {
        previous,
        matches: (other: number): boolean => offset === other,
    };
}

function readRecordSnapshot(offset: number): number {
    const result = makeRecordSnapshot(offset);
    const previous = result.previous;
    if (!result.matches(offset) || previous === undefined) return -1;
    previous.offset = offset + 2;
    console.log(previous === result.previous, previous === makeRecordSnapshot(offset).previous);
    return result.previous ? result.previous.offset : -2;
}

function readUncheckedSnapshot(offset: number): number {
    const result = makeRecordSnapshot(offset);
    if (!result.matches(offset)) return -2;
    // @ts-ignore: exercise the runtime check for a missing result field.
    return result.previous.offset;
}

console.log(readRecordSnapshot(-1), readRecordSnapshot(4));
try { readUncheckedSnapshot(-1); } catch { console.log("missing snapshot record"); }

function makeFlagWithMatcher(value: number) {
    return {
        flag: value > 0,
        matches: ++value > 0
            ? (pattern: (string | number)[]): boolean => pattern[0] === value
            : (pattern: (string | number)[]): boolean => pattern[0] === "other",
        selectedAt: value,
    };
}

const positiveFlag = makeFlagWithMatcher(4);
const negativeFlag = makeFlagWithMatcher(-1);
console.log(positiveFlag.flag, negativeFlag.flag, positiveFlag.selectedAt, negativeFlag.selectedAt);

function snapshotField(label: string, value: number): number {
    console.log(label, value);
    if (value < 0) throw new Error("negative snapshot");
    return value;
}

function makeSnapshot(initial: number, forward: boolean) {
    let count = initial;
    function increment(): number { return ++count; }
    function decrement(): number { return --count; }
    return {
        count,
        beforeSelector: snapshotField("before selector", count),
        step: ++count > 0 && forward ? increment : decrement,
        afterSelector: snapshotField("after selector", count),
        read: (): number => count,
    };
}

const snapshot = makeSnapshot(2, true);
console.log(snapshot.count, snapshot.beforeSelector, snapshot.afterSelector, snapshot.step(), snapshot.read());
console.log(snapshot.count, snapshot.afterSelector);
try { makeSnapshot(-1, true).read(); }
catch { console.log("caught snapshot initializer"); }
