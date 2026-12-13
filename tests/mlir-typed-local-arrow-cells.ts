export {};

function processRows(count: number): number {
    let sourceRow: number = 0;
    let headerPending: boolean = true;
    const consume = (skip: boolean): number => {
        sourceRow++;
        if (headerPending) {
            headerPending = false;
            return 0;
        }
        return skip ? 0 : sourceRow;
    };
    const fail = (): number => {
        sourceRow += 10;
        throw new Error("stop");
    };

    let total: number = 0;
    for (let i: number = 0; i < count; ++i) total += consume(i === 2);
    sourceRow += 2;
    total += consume(++sourceRow < 0);
    try {
        fail();
    } catch {
        total += consume(false);
    }
    return 100 * total + sourceRow;
}

console.log(processRows(5), processRows(2));

function growBuffer(input: Uint8Array, buffer?: Uint8Array): Uint8Array {
    if (!buffer) buffer = new Uint8Array(1);
    const grow = (size: number): void => {
        const length = buffer!.length;
        if (size > length) {
            const next = new Uint8Array(Math.max(length * 2, size));
            next.set(buffer!);
            buffer = next;
        }
    };
    grow(input.length);
    buffer.set(input);
    return buffer;
}

function replaceThenThrow(): number {
    let buffer = new Uint8Array([3]);
    const original = buffer;
    const replace = (): void => {
        buffer = new Uint8Array([8]);
        throw new Error("after replacement");
    };
    const read = (): number => buffer[0];
    let threw = false;
    try {
        replace();
    } catch {
        threw = true;
    }
    return threw ? read() * 10 + original[0] : 0;
}

const destination = new Uint8Array([9, 9, 9]);
const grown = growBuffer(new Uint8Array([4, 5]));
const reused = growBuffer(new Uint8Array([6]), destination);
console.log(grown.length, grown[0], grown[1], reused[0], destination[0], destination[1]);
console.log(replaceThenThrow(), replaceThenThrow());

let lengths = 0;
function countedLength(length: number): number {
    lengths++;
    return length;
}
function rebuildWithAlias(length: number): Uint8Array {
    let buffer = new Uint8Array([7]);
    const rebuild = (): void => {
        const next = new Bytes(countedLength(length));
        next.set(buffer);
        buffer = next;
    };
    rebuild();
    return buffer;
}
try {
    rebuildWithAlias(4);
} catch {
    console.log("uninitialized", lengths);
}
const Bytes = Uint8Array;
const ready = rebuildWithAlias(3);
console.log(ready.length, ready[0], lengths);

function writeLengths(count: number): number {
    const codes = new Uint16Array(count);
    let index: number = 0, initial: number = 12 + index;
    const write = (value: number): void => { codes[index++] = value; };
    for (let i: number = 0; i < count; ++i) write(initial + i), initial += 10;
    console.log(codes[0], codes[count - 1]);
    return index;
}
console.log(writeLengths(3), writeLengths(1), writeLengths(0));

function countBatches(initial: number): number {
    let count: number = initial;
    const first = append(3);
    function append(size: number): number {
        count += size;
        return count;
    }
    function current(): number { return count; }
    const second = append(4);
    console.log(first, second);
    return current();
}

console.log(countBatches(5), countBatches(20));

function checkRange(label: number, allowed: boolean): boolean {
    console.log("checked", label);
    return allowed;
}

function countWithoutRange(range: { offset: number } | undefined, allowed: boolean): number {
    const bounds = range;
    if (bounds) return bounds.offset;
    const visit = (): boolean =>
        checkRange(1, allowed) && (!range || checkRange(2, allowed));
    return visit() ? 4 : 2;
}

console.log(countWithoutRange(undefined, false), countWithoutRange(undefined, true));

function forwardMissingRange(allowed: boolean, range: { offset: number } | undefined): number {
    return countWithoutRange(range, checkRange(3, allowed));
}

function forwardMissingAgain(range: { offset: number } | undefined): number {
    return forwardMissingRange(checkRange(4, true), range);
}

console.log(forwardMissingAgain(undefined));

function walk(seed: number, depth: number): number {
    let visits: number = 0;
    function even(left: number): number { return left === 0 ? finish() : odd(left - 1); }
    function odd(left: number): number {
        visits++;
        return left === 0 ? seed : even(left - 1);
    }
    function finish(): number { return visits; }
    return even(depth) + visits;
}

console.log(walk(20, 4), walk(20, 5));

function readSplitLines(text: string): void {
    const lines = text.split(/\n/);
    let index = 0;
    function consume(): string { return lines[index++]; }
    function changeFirstAndRead(): string {
        lines[0] = "changed";
        return consume();
    }
    console.log(changeFirstAndRead(), lines[0], consume(), index);
}

readSplitLines("one\ntwo\n");

function readSplitAlias(text: string): void {
    const source = text.split(",");
    const fields = source;
    const replace = (): void => { fields[1] = "updated"; };
    replace();
    console.log(source[1]);
}

readSplitAlias("first,second");

interface Entry { position: number; width: number }

function makeEntries(text: string): Entry[] {
    const lines = text.split(/\n/);
    const entries: Entry[] = [];
    let position = 0;
    function fillEntry(entry: Entry): void {
        entry.width = lines[position++].length;
    }
    function readEntry(): Entry {
        const entry = { position, width: 0 };
        fillEntry(entry);
        return entry;
    }
    function append(): void { entries.push(readEntry()); }
    entries.push(readEntry());
    append();
    append();
    return entries;
}

const parsedEntries = makeEntries("first\nsecond\nx");
console.log(parsedEntries.length, parsedEntries[0].position, parsedEntries[1].width, parsedEntries[2].width);
console.log(parsedEntries[0] === parsedEntries[1], parsedEntries[0] === parsedEntries[0]);

interface Header { title?: string; line: number }

function readHeaders(text: string, first: number): Header[] {
    const lines = text.split(/\n/);
    const headers: Header[] = [];
    let line = first;
    function readTitle(header: Header): void {
        header.title = lines[line++];
        header.line = line;
    }
    function append(before: boolean): void {
        const header: Header = { title: "initial", line: -1 };
        const alias = header;
        if (before) readTitle(alias);
        headers.push(header);
        if (!before) readTitle(alias);
    }
    append(true);
    append(false);
    return headers;
}

const headers = readHeaders("alpha\nbeta\n", 1);
console.log(headers[0].title, headers[0].line, headers[1].title === "", headers[1].line);
const missingTitles = readHeaders("alpha", 2);
console.log(missingTitles[0].title === undefined, missingTitles[1].title === undefined);

function runStaggeredWorker(early: boolean): number {
    let result = 1;
    const finish = (): number => ++result;
    if (early) return finish();

    let steps = 10;
    const advance = (): number => {
        steps++;
        result++;
        return finish() + steps;
    };
    const first = advance();
    return first + advance();
}

console.log(runStaggeredWorker(true), runStaggeredWorker(false), runStaggeredWorker(true));

class TokenComparison<T> {
    compare(oldTokens: T[], newTokens: T[], early: boolean): number {
        let matches = 0;
        const finish = (): number => matches;
        if (early) return finish();

        let index = 0;
        const advance = (): number => {
            if (oldTokens[index] === newTokens[index]) matches++;
            index++;
            return finish();
        };
        while (index < oldTokens.length && index < newTokens.length) advance();
        return finish();
    }
}

class LineTokenComparison extends TokenComparison<string> {}
const tokenComparison = new LineTokenComparison();
console.log(tokenComparison.compare(["a", "b"], ["a", "c"], false),
    tokenComparison.compare(["a"], ["a"], true), tokenComparison.compare([], [], false));

class IndexedArrayWrites {
    change(values: string[], replacement: string): string {
        const write = (): void => { values[0] = replacement; };
        write();
        return values[0];
    }

    sum(values: number[]): number {
        const read = (index: number): number => values[index];
        return read(0) + read(1);
    }
}

const indexedArrayWrites = new IndexedArrayWrites();
const originalRows = ["old"];
console.log(indexedArrayWrites.change(originalRows, "new"), originalRows[0], indexedArrayWrites.sum([2, 5]));

interface CapturedSettings {
    step?: number;
    compare?: (left: number, right: number) => number;
}

function scoreCapturedSettings(settings: CapturedSettings): number {
    if (settings.compare) return settings.compare(1, 2);
    return settings.step ?? 2;
}

class EmptySettingsReader {
    score = scoreCapturedSettings;

    run(settings: CapturedSettings, early: boolean): number {
        let total = 0;
        const finish = (): number => this.score(settings) + total;
        if (false) {
            setTimeout(() => { console.log(settings.step); }, 0);
        }
        if (early) return finish();
        let calls = 0;
        const advance = (): number => {
            calls++;
            total += settings.step ?? 3;
            return finish() + calls;
        };
        return advance();
    }
}

const emptySettingsReader = new EmptySettingsReader();
console.log(emptySettingsReader.run({}, true), emptySettingsReader.run({}, false));

class DefaultSettingsReader {
    read(settings: CapturedSettings = {}): number {
        return settings.step ?? 7;
    }
}

const defaultSettingsReader = new DefaultSettingsReader();
function forwardOmittedSettings(settings?: CapturedSettings): number {
    return defaultSettingsReader.read(settings);
}
console.log(forwardOmittedSettings(), forwardOmittedSettings(undefined));

type SettingsCallback = (step: number) => void;
type WorkerSettings = { callback?: SettingsCallback; step?: number };

class NormalizedSettingsReader {
    run(seed: number, settings: WorkerSettings | SettingsCallback = {}): number {
        if (typeof settings === "function") {
            settings = { step: 100 };
        } else if ("callback" in settings) {
            settings = { step: 200 };
        }
        return this.finish(seed, settings);
    }

    private finish(seed: number, settings: WorkerSettings): number {
        const read = (): number => seed + (settings.step ?? 0);
        return read();
    }
}

const normalizedSettingsReader = new NormalizedSettingsReader();
console.log(normalizedSettingsReader.run(3), normalizedSettingsReader.run(5, {}), normalizedSettingsReader.run(8, undefined));

class ScheduledSettingsReader {
    run(seed: number, settings: WorkerSettings = {}): number {
        let callback: SettingsCallback | undefined;
        if ("callback" in settings) callback = settings.callback;
        return this.finish(seed, callback);
    }

    private finish(seed: number, callback: SettingsCallback | undefined): number {
        const read = (): number => {
            if (callback) setTimeout(() => { callback(seed); }, 0);
            return seed + 1;
        };
        if (callback) setTimeout(() => { callback(seed + 1); }, 0);
        return read();
    }
}

const scheduledSettingsReader = new ScheduledSettingsReader();
console.log(scheduledSettingsReader.run(3), scheduledSettingsReader.run(5, {}));

function forwardExplicitSettings(settings?: WorkerSettings): number {
    return scheduledSettingsReader.run(7, settings);
}
console.log(forwardExplicitSettings({}));
console.log(forwardExplicitSettings(), forwardExplicitSettings(undefined));

class PopulatedSettingsReader {
    run(settings: WorkerSettings | SettingsCallback = {}): number {
        let callback: SettingsCallback | undefined;
        if (typeof settings === "function") {
            callback = settings;
            settings = {};
        } else if ("callback" in settings) {
            callback = settings.callback;
        }
        return this.finish(settings, callback);
    }

    private finish(settings: WorkerSettings, callback: SettingsCallback | undefined): number {
        const read = (): number => {
            if (callback) setTimeout(() => { callback(0); }, 0);
            return settings.step ?? 2;
        };
        return read();
    }
}

const populatedSettingsReader = new PopulatedSettingsReader();
function forwardPopulatedSettings(settings?: WorkerSettings): number {
    return populatedSettingsReader.run(settings);
}
console.log(forwardPopulatedSettings({ step: 8 }), forwardPopulatedSettings({ step: 13 }));
console.log(forwardPopulatedSettings(), forwardPopulatedSettings(undefined));

class UpdatingSettingsReader {
    run(settings: { step?: number } = {}): number {
        settings.step = (settings.step ?? 0) + 1;
        return settings.step;
    }
}

const updatingSettingsReader = new UpdatingSettingsReader();
function updateSettings(settings?: { step?: number }): number {
    return updatingSettingsReader.run(settings);
}

const updatedSettings = { step: 4 };
console.log(updateSettings(), updateSettings(undefined), updateSettings(updatedSettings), updatedSettings.step);
