export {};

class First {
    readonly amount: number = 5;
    readonly label: string = "first";
    readonly ready: boolean = false;

    #add(value: number): number { return this.amount + value; }
    read(value: number): number { return this.#add(value); }
}

class Second {
    readonly amount: number = 5;
    readonly label: string = "second";
    readonly ready: boolean = true;

    #add(value: number): number { return this.amount - value; }
    read(value: number): number { return this.#add(value); }
}

const first = new First();
const otherFirst = new First();
const second = new Second();
function readFirst(): number { return first.read(2); }

console.log(readFirst());
console.log(otherFirst.read(4));
console.log(second.read(2));
console.log(first.label);
console.log(second.label);
console.log(first.ready);
console.log(second.ready);

function argumentNumber(): number { console.log("number argument"); return 7; }
function argumentText(): string { console.log("string argument"); return "legacy"; }
function argumentFlag(): boolean { console.log("boolean argument"); return false; }

type LegacyFields = { value: number; label: string; ready: boolean; constant: number };

function readFunctionConstructor(): number {
    const Legacy: any = function(this: any, value: number, label: string, ready: boolean): void {
        this.value = value;
        this.label = label;
        this.ready = ready;
        this.constant = -2;
    };
    const local = new Legacy(argumentNumber(), argumentText(), argumentFlag()) as LegacyFields;
    console.log(local.label, local.ready, local.constant);
    console.log((new Legacy(8, "second", true) as LegacyFields).label);
    return local.value;
}

console.log(readFunctionConstructor());

function readTicket(): number {
    return Ticket.number;
}

try { readTicket(); }
catch { console.log("class is uninitialized"); }

let nextTicket: number = 0;
class Ticket {
    static get number(): number {
        return ++nextTicket;
    }
    static get label(): string { return "ticket"; }
    static get ready(): boolean { return true; }
    number(): number { return -1; }
}

console.log(readTicket());
Ticket.number;
console.log(Ticket.number, Ticket.label, Ticket.ready, new Ticket().number());

class CallbackCounter {
    private readonly callback: (value: number) => number;

    constructor(callback: (value: number) => number) {
        this.callback = callback;
    }

    add(value: number): number { return this.callback(value); }
}

let callbackTotal: number = 0;
const accumulated = new CallbackCounter((value: number): number => callbackTotal += value);
const discounted = new CallbackCounter((value: number): number => callbackTotal -= value * 2);
console.log(accumulated.add(7), discounted.add(2), accumulated.add(5), callbackTotal);
const passThrough = new CallbackCounter((value: number): number => value);
const callbackInputs: number[] = [1];
console.log(passThrough.add(callbackInputs[4]) === undefined);

class Listener {
    private readonly callback: (value: number) => void;

    constructor(callback: (value: number) => void) {
        this.callback = callback;
    }

    accept(value: number): number {
        this.callback(value);
        return value;
    }
}

const listener = new Listener((value: number): void => { callbackTotal += value; });
console.log(listener.accept(4), callbackTotal);

class ByteListener {
    private readonly onData: (data: Uint8Array, final: boolean) => void;

    constructor(onData: (data: Uint8Array, final: boolean) => void) {
        this.onData = onData;
    }

    push(data: Uint8Array, final: boolean): number {
        this.onData(data, final);
        return data.length;
    }
}

const plus = new ByteListener((data: Uint8Array, final: boolean): void => {
    data[0] += final ? 1 : 2;
});
const times = new ByteListener((data: Uint8Array, final: boolean): void => {
    data[0] *= final ? 3 : 4;
});
const buffer = new Uint8Array([5, 7, 9]);
const slice = buffer.subarray(1);
console.log(plus.push(buffer, false), times.push(slice, true));
console.log(plus.push(slice, true), times.push(buffer, false));
console.log(buffer[0], buffer[1], buffer[2]);

let constructorOrder: number = 0;
function counterInput(value: number): number {
    constructorOrder = constructorOrder * 10 + 1;
    return value;
}

class ConfiguredCounter {
    amount: number;
    label!: string;
    ready!: boolean;
    readonly scale: number = 2;

    constructor(start: number) {
        constructorOrder = constructorOrder * 10 + (this.hasLabel() ? 9 : 2);
        this.amount = start * this.scale;
        if (start < 0) return;
        if (start === 0) throw new Error("zero");
        this.label = "ready";
        this.ready = true;
        constructorOrder = constructorOrder * 10 + 3;
    }

    hasLabel(): boolean { return this.label !== undefined; }
    add(value: number): number { return this.amount = this.amount + value; }
}

const configured = new ConfiguredCounter(counterInput(5));
const partial = new ConfiguredCounter(counterInput(-2));
try { console.log(new ConfiguredCounter(counterInput(0)).amount); }
catch { constructorOrder = constructorOrder * 10 + 4; }
console.log(constructorOrder, configured.add(1), partial.amount);
console.log(configured.label, configured.ready, partial.label === undefined, partial.ready === undefined);

let defaultOrder: number = 0;
function constructorDefault(value: number): number {
    defaultOrder = defaultOrder * 10 + value;
    return value;
}

class DefaultCounter {
    private readonly base: number = 2;
    value: number;
    enabled: boolean;

    constructor(start: number = constructorDefault(this.base),
                width: number = constructorDefault(start + 1), enabled: boolean = true) {
        this.value = start * width;
        this.enabled = enabled;
    }
}

const defaultCounter = new DefaultCounter();
const explicitCounter = new DefaultCounter(undefined, constructorDefault(4), false);
const zeroCounter = new DefaultCounter(0, 3);
console.log(defaultOrder, defaultCounter.value, defaultCounter.enabled);
console.log(explicitCounter.value, explicitCounter.enabled, zeroCounter.value, zeroCounter.enabled);

class DefaultBeforeRequired {
    result: number;
    constructor(start: number = 4, multiplier: number) {
        this.result = start * multiplier;
    }
}

console.log(new DefaultBeforeRequired(undefined, 3).result);

class BytePublisher {
    private bytes: Uint8Array;
    private onData?: (bytes: Uint8Array) => void;

    constructor(onData?: (bytes: Uint8Array) => void) {
        this.bytes = new Uint8Array(3);
        this.onData = onData;
    }

    publish(value: number): number {
        this.bytes[0] = value;
        if (!this.onData) return value;
        this.onData(this.bytes);
        return this.bytes[0];
    }
}

let published: number = 0;
const quiet = new BytePublisher();
const silent = new BytePublisher(undefined);
const loud = new BytePublisher((bytes: Uint8Array): void => { published += bytes[0]; });
console.log(quiet.publish(7), silent.publish(8), loud.publish(12), published);

class RequiredListener {
    private value: number;
    private callback: (value: number) => number;
    constructor(initial: number, callback: (value: number) => number) {
        this.value = initial + 1;
        this.callback = callback;
    }
    read(): number { return this.callback(this.value); }
}

console.log(new RequiredListener(4, (value: number): number => value * 2).read());

let selectionOrder: number = 0;
function selects(mode: number, expected: number): boolean {
    selectionOrder = selectionOrder * 10 + expected;
    return mode === expected;
}

function publishSelected(mode: number): number {
    const publisher = new BytePublisher(selects(mode, 1)
        ? (bytes: Uint8Array): void => { bytes[0] += 3; }
        : selects(mode, 2)
            ? (bytes: Uint8Array): void => { bytes[0] *= 2; }
            : undefined);
    return publisher.publish(5);
}

console.log(publishSelected(1), publishSelected(2), publishSelected(0), selectionOrder);

interface FrameOptions { size: number; dictionary?: Uint8Array | null; }
let dictionaryCopies: number = 0;
class FrameBuffer {
    private bytes: Uint8Array;
    constructor(options?: FrameOptions) {
        this.bytes = new Uint8Array(options ? options.size : 2);
        if (options && options.dictionary) {
            dictionaryCopies++;
            const prefix = options.dictionary.subarray(0, 2);
            if (prefix.length > 0) prefix[0] += 1;
            this.bytes.set(prefix);
        }
    }
    score(): number { return this.bytes.length + this.bytes[0]; }
}

const dictionary = new Uint8Array([8, 3, 2]);
const slicedOptions: FrameOptions = { size: 4, dictionary: dictionary.subarray(1) };
console.log(new FrameBuffer({ size: 4, dictionary }).score(),
    new FrameBuffer(slicedOptions).score(),
    new FrameBuffer({ size: 2, dictionary: undefined }).score(),
    new FrameBuffer({ size: 2, dictionary: null }).score(),
    new FrameBuffer({ size: 2, dictionary: new Uint8Array(0) }).score(),
    new FrameBuffer({ size: 2 }).score(), new FrameBuffer().score(), dictionaryCopies, dictionary[0], dictionary[1]);

let defaultFrameCalls: number = 0;
function defaultFrameSize(): number { return ++defaultFrameCalls + 2; }

class DefaultFrame {
    private value: number;
    constructor(options: { size: number; prefix: number } = { size: defaultFrameSize(), prefix: 6 }) {
        this.value = options.size + options.prefix;
    }
    score(): number { return this.value; }
}

console.log(new DefaultFrame().score(), new DefaultFrame({ size: 5, prefix: 2 }).score(),
    new DefaultFrame(undefined).score(), defaultFrameCalls);

type FrameHandler = (bytes: Uint8Array) => void;
interface StreamFrameOptions { size?: number; dictionary?: Uint8Array | null; }

let prefixBoundsCalls: number = 0;
function prefixEnd(): number { prefixBoundsCalls++; return 2; }

class StreamFrame {
    private bytes: Uint8Array;
    private onData?: FrameHandler;

    constructor(options: StreamFrameOptions, onData?: FrameHandler);
    constructor(onData?: FrameHandler);
    constructor(options?: StreamFrameOptions | FrameHandler, onData?: FrameHandler) {
        if (typeof options == "function") onData = options as FrameHandler, options = {};
        this.onData = onData;
        this.bytes = new Uint8Array(options ? ((options as StreamFrameOptions).size ?? 2) : 3);
        const prefix = options && (options as StreamFrameOptions).dictionary &&
            (options as StreamFrameOptions).dictionary!.subarray(0, prefixEnd());
        this.copyPrefix(new Uint8Array(0));
        if (prefix) this.copyPrefix(prefix);
    }

    private copyPrefix(prefix: Uint8Array): void { this.bytes.set(prefix); }

    publish(): number {
        if (this.onData) this.onData(this.bytes);
        return this.bytes.length + this.bytes[0];
    }
}

let streamBytesSeen: number = 0;
const callbackFirstFrame = new StreamFrame((bytes: Uint8Array): void => { streamBytesSeen += bytes.length; });
const secondCallbackFrame = new StreamFrame((bytes: Uint8Array): void => { bytes[0] = 1; });
const optionsFirstFrame = new StreamFrame({ size: 4, dictionary: new Uint8Array([5, 8, 3]).subarray(1) },
    (bytes: Uint8Array): void => { streamBytesSeen += bytes[0]; });
console.log(callbackFirstFrame.publish(), secondCallbackFrame.publish(), optionsFirstFrame.publish(),
    new StreamFrame().publish(), new StreamFrame(undefined).publish(),
    new StreamFrame({ dictionary: null }).publish(),
    new StreamFrame({ dictionary: new Uint8Array(0) }).publish(), streamBytesSeen, prefixBoundsCalls);

class Decoder {
    private state: { index: number };

    constructor(initial: number) {
        this.state = { index: initial + 1 };
        this.advance(1);
    }

    advance(by: number): number {
        const state = this.state;
        state.index = state.index + by;
        return state.index;
    }
}

const firstDecoder = new Decoder(2);
const secondDecoder = new Decoder(4);
console.log(firstDecoder.advance(3), secondDecoder.advance(1), firstDecoder.advance(1));

class ByteDecoder {
    private buffer = new Uint8Array(2);

    private append(bytes: Uint8Array, offset?: number): void {
        if (bytes.length === 0) return;
        this.buffer.set(bytes, offset ?? 1);
    }

    push(bytes: Uint8Array, offset?: number, copy?: boolean): void {
        if (copy !== false) this.append(bytes, offset);
    }

    first(): number { return this.buffer[0]; }
    last(): number { return this.buffer[1]; }
}

const byteDecoder = new ByteDecoder();
const byteInput = new Uint8Array([5, 7]);
console.log(byteDecoder.push(byteInput.subarray(1)) === undefined, byteDecoder.first(), byteDecoder.last());
byteDecoder.push(new Uint8Array(0));
byteDecoder.push(new Uint8Array([8]), 0, false);
console.log(byteDecoder.first(), byteDecoder.last());
console.log(byteDecoder.push(new Uint8Array([9]), void byteDecoder.push(byteInput.subarray(0, 1), 0, true),
    void byteDecoder.push(new Uint8Array(0))), byteDecoder.first(), byteDecoder.last());

interface DecoderState { bytes: number; position?: number; finished?: boolean; }
let stateInitializationOrder: number = 0;
function stateNumber(value: number): number {
    stateInitializationOrder = stateInitializationOrder * 10 + value;
    return value;
}

const advanceDecoderState = (state: DecoderState, position: number): void => {
    state.position = position;
    state.finished = false;
};

function decoderStateLength(state: DecoderState): number { return state.bytes; }

class OptionalStateDecoder {
    private state: DecoderState;

    constructor() {
        this.state = { position: stateNumber(1), bytes: stateNumber(2) };
    }

    advance(): void {
        const state = this.state;
        advanceDecoderState(state, 0);
    }

    clear(): void { this.state = { bytes: 4 }; }
    position(): number { return this.state.position ?? -1; }
    length(): number { return decoderStateLength(this.state); }
    finalStatus(): number { return this.state.finished === undefined ? 0 : this.state.finished ? 1 : 2; }

    advancePosition(): number { return this.state.position!++; }
    maskPosition(): number { return this.state.position! &= 7; }

    private replaceState(): number {
        this.state = { bytes: 50 };
        return 4;
    }

    updateOriginal(): number {
        const original = this.state;
        this.state.bytes += this.replaceState();
        return original.bytes * 100 + this.state.bytes;
    }
}

const optionalStateDecoder = new OptionalStateDecoder();
console.log(optionalStateDecoder.position(), optionalStateDecoder.length(), optionalStateDecoder.finalStatus(), stateInitializationOrder);
optionalStateDecoder.advance();
console.log(optionalStateDecoder.position(), optionalStateDecoder.finalStatus());
optionalStateDecoder.clear();
console.log(optionalStateDecoder.position(), optionalStateDecoder.length(), optionalStateDecoder.finalStatus());
console.log(optionalStateDecoder.advancePosition(), optionalStateDecoder.maskPosition(), optionalStateDecoder.position(),
    optionalStateDecoder.updateOriginal());
const standaloneDecoderState: DecoderState = { bytes: 8 };
console.log(advanceDecoderState(standaloneDecoderState, 4) === undefined,
    standaloneDecoderState.position, standaloneDecoderState.finished);

class CompoundCounter { value = 1; }
const compoundCounters = [new CompoundCounter()];
let compoundEffects: number = 0;
function increaseCounter(): number { compoundEffects++; return 2; }
function addToCounter(index: number): number { return compoundCounters[index].value += increaseCounter(); }

console.log(addToCounter(0), compoundEffects);
try { addToCounter(3); }
catch { console.log("missing counter", compoundEffects); }

interface DecoderTableState { table?: Uint16Array; }
const installDecoderTable = (state: DecoderTableState, words: Uint16Array): void => { state.table = words; };

class TableDecoder {
    private state: DecoderTableState;
    constructor() { this.state = {}; }
    ready(): boolean { return !!this.state.table; }
    install(words: Uint16Array): void { installDecoderTable(this.state, words); }
    first(): number {
        const table = this.state.table;
        return table ? (table.length ? table[0] : -2) : -1;
    }
    reset(): void { this.state = {}; }
}

const tableDecoder = new TableDecoder();
console.log(tableDecoder.ready(), tableDecoder.first());
tableDecoder.install(new Uint16Array(0));
console.log(tableDecoder.ready(), tableDecoder.first());
tableDecoder.install(new Uint16Array([300, 700]));
console.log(tableDecoder.ready(), tableDecoder.first());
tableDecoder.reset();
console.log(tableDecoder.ready(), tableDecoder.first());

class ByteStreamer {
    private bytes = new Uint8Array(1);
    private subscriber?: (bytes: Uint8Array) => void;
    constructor(subscriber?: (bytes: Uint8Array) => void) { this.subscriber = subscriber; }
    private emit(): void {
        // @ts-expect-error The checker does not track the closed constructor call sites.
        this.subscriber(this.bytes);
    }
    send(): number {
        this.emit();
        return this.bytes[0];
    }
}

function streamByte(useFirst: boolean): number {
    const stream = new ByteStreamer(useFirst
        ? (bytes: Uint8Array): void => { bytes[0] = 3; }
        : (bytes: Uint8Array): void => { bytes[0] = 6; });
    return stream.send();
}

console.log(streamByte(true), streamByte(false));

interface RetainedSettings { size?: number; }

class RetainedSettingsStage {
    private options: RetainedSettings;
    constructor(options?: RetainedSettings) { this.options = options || {}; }
    resize(size: number): void { this.options.size = size; }
    size(): number { return this.options.size ?? 0; }
}

const sharedSettings: RetainedSettings = { size: 7 };
const sharedStage = new RetainedSettingsStage(sharedSettings);
const firstEmptyStage = new RetainedSettingsStage();
const secondEmptyStage = new RetainedSettingsStage(undefined);
sharedStage.resize(9);
firstEmptyStage.resize(4);
console.log(sharedSettings.size, firstEmptyStage.size(), secondEmptyStage.size());
sharedSettings.size = 12;
console.log(sharedStage.size());

class RetainedFrame {
    private options: RetainedSettings;
    private onData?: FrameHandler;
    constructor(options: RetainedSettings, onData?: FrameHandler);
    constructor(onData?: FrameHandler);
    constructor(options?: RetainedSettings | FrameHandler, onData?: FrameHandler) {
        if (typeof options === "function") onData = options as FrameHandler, options = {};
        this.onData = onData;
        this.options = (options as RetainedSettings) || {};
    }
    publish(): void {
        if (this.onData) this.onData(new Uint8Array(this.options.size ?? 2));
    }
}

let retainedFrameOrder: number = 0;
new RetainedFrame((bytes: Uint8Array): void => { retainedFrameOrder = bytes.length; }).publish();
new RetainedFrame({ size: ++retainedFrameOrder + 1 },
    (bytes: Uint8Array): void => { retainedFrameOrder = retainedFrameOrder * 10 + bytes.length; }).publish();
console.log(retainedFrameOrder);

interface ReaderState { count: number; empty?: boolean; }
interface ReaderOptions { count?: number; limit?: number; }

function advanceReaderState(state?: ReaderState): number {
    if (!state) state = { count: 17 };
    state.count = (state.count ?? 0) + 1;
    return state.count;
}

class ResettableReader {
    private state: ReaderState;
    private options: ReaderOptions;
    constructor(options?: ReaderOptions) {
        this.options = options || {};
        this.state = { count: 8 };
    }
    reset(): void { this.state = this.options = {} as ReaderState & ReaderOptions; }
    count(): number { return this.state.count ?? -1; }
    limit(): number { return this.options.limit ?? 10; }
    setCount(count: number): void { this.options.count = count; }
    advance(): number { return advanceReaderState(this.state); }
}

const readerOptions: ReaderOptions = { limit: 12 };
const resettableReader = new ResettableReader(readerOptions);
const anotherReader = new ResettableReader();
console.log(resettableReader.count(), resettableReader.limit(), anotherReader.count());
resettableReader.reset();
console.log(resettableReader.count(), resettableReader.limit(), readerOptions.limit);
resettableReader.setCount(6);
console.log(resettableReader.count(), anotherReader.count());
resettableReader.reset();
console.log(resettableReader.count(), anotherReader.count());
console.log(advanceReaderState(), resettableReader.advance(), anotherReader.advance(),
    advanceReaderState(undefined), resettableReader.limit());

class BufferedWindow {
    private state: { source?: Uint8Array };
    private buffer: Uint8Array;
    constructor(state?: { source?: Uint8Array }) {
        this.state = state || {};
        this.buffer = new Uint8Array(4);
    }
    install(source: Uint8Array): void { this.state.source = source; }
    copyTail(): number {
        if (this.state.source) {
            const tail = this.state.source.subarray(-2);
            this.buffer.set(tail);
            return tail.length;
        }
        return 0;
    }
    private clearAndOffset(): number { this.state = {}; return -1; }
    takeTail(): number {
        if (this.state.source) {
            const tail = this.state.source.subarray(this.clearAndOffset());
            this.buffer.set(tail);
            return tail.length;
        }
        return 0;
    }
    first(): number { return this.buffer[0]; }
}

const bufferedWindow = new BufferedWindow();
console.log(bufferedWindow.copyTail(), bufferedWindow.first());
bufferedWindow.install(new Uint8Array([3, 7, 11]));
console.log(bufferedWindow.copyTail(), bufferedWindow.first());
bufferedWindow.install(new Uint8Array(0));
console.log(bufferedWindow.copyTail(), bufferedWindow.first());
bufferedWindow.install(new Uint8Array([4, 8, 12]));
console.log(bufferedWindow.takeTail(), bufferedWindow.first(), bufferedWindow.takeTail());

const sharedWindowSource = new Uint8Array([2, 6, 10]);
const sharedWindowOptions = { source: sharedWindowSource };
const aliasedWindow = new BufferedWindow(sharedWindowOptions);
sharedWindowSource[1] = 13;
console.log(aliasedWindow.copyTail(), aliasedWindow.first());
const literalWindow = new BufferedWindow({ source: new Uint8Array([5, 9]) });
console.log(literalWindow.copyTail(), literalWindow.first());

class RetainedWindow {
    private options: { source?: Uint8Array };
    private buffer: Uint8Array;
    constructor(options?: { source?: Uint8Array }) {
        this.options = options || {};
        this.buffer = new Uint8Array(4);
    }
    first(): number {
        if (this.options.source) {
            const slice = this.options.source.subarray(0);
            this.buffer.set(slice);
            return this.buffer[0];
        }
        return -1;
    }
}

const windowBacking = new Uint8Array([2, 6, 10]);
const windowView = windowBacking.subarray(1, 2);
const retainedViewOptions = windowBacking.length === 3 ? { source: windowView } : {};
const retainedView = new RetainedWindow(retainedViewOptions);
windowBacking[1] = 13;
console.log(retainedView.first(), new RetainedWindow({ source: windowBacking }).first(),
    new RetainedWindow({ source: windowBacking.subarray(1, 1) }).first(), new RetainedWindow().first(),
    new RetainedWindow({ source: undefined }).first());

class CopiedWindow {
    private buffer: Uint8Array;
    constructor(options?: { source?: Uint8Array }) {
        const slice = options && options.source && options.source.subarray(0);
        this.buffer = new Uint8Array(4);
        if (slice) this.buffer.set(slice);
    }
    first(): number { return this.buffer[0]; }
}

const copiedWindow = new CopiedWindow(retainedViewOptions);
const emptyCopiedWindow = new CopiedWindow();
windowBacking[1] = 21;
console.log(retainedView.first(), copiedWindow.first(), emptyCopiedWindow.first());

function normalizeLine(text: string): string { return text.trim(); }

class LineReader {
    normalize = normalizeLine;
    readonly prefix = "line ";
    read(text: string): string { return this.prefix + this.normalize(text); }
}

class OtherLineReader {
    trim = normalizeLine;
}

const lineReaders: LineReader[] = [new LineReader()];
console.log(lineReaders[0].normalize(" a "), lineReaders[0].read(" b "),
    new OtherLineReader().trim(" c "), normalizeLine(" d "));
function argumentEffect(): string {
    console.log("evaluated argument");
    return " e ";
}
try { lineReaders[1].normalize(argumentEffect()); }
catch { console.log("missing reader"); }

function splitLine(text: string, options: { delimiter: string }): string[] {
    return text.split(options.delimiter);
}
class DelimitedLineReader { split = splitLine; }
const delimitedReader = new DelimitedLineReader();
const tokens: string[] = delimitedReader.split("a:b:c", { delimiter: ":" });
console.log(tokens.length, tokens[1], splitLine("d/e", { delimiter: "/" })[0]);

class ScalarBase {
    compute(value: number): number { return this.adjust(value); }
    adjust(value: number): number { return value + 1; }
}
class ScalarDerived extends ScalarBase {
    multiplier: number = 2;
    override adjust(value: number): number { return super.adjust(value) * this.multiplier; }
}
const inherited = new ScalarDerived();
console.log(inherited.compute(4), inherited.adjust(8));
inherited.multiplier = 3;
console.log(inherited.compute(5));

class TokenPolicy {
    get useLongestToken(): boolean { return false; }
    choose(): boolean { return this.useLongestToken; }
}
class WordPolicy extends TokenPolicy {
    reads: number = 0;
    override get useLongestToken(): boolean {
        return !super.useLongestToken && ++this.reads % 2 === 1;
    }
}
const policies: WordPolicy[] = [new WordPolicy()];
policies[0].useLongestToken;
console.log(policies[0].choose(), policies[0].useLongestToken, policies[0].choose(), policies[0].reads);
try { policies[1].useLongestToken; }
catch { console.log("missing policy"); }

class ScoringPolicy {
    get score(): number { return 3; }
    choose(): number { return this.score; }
}
class FixedScoringPolicy extends ScoringPolicy {
    // @ts-expect-error Define-style class fields shadow inherited accessors in JavaScript.
    override score: number = 8;
}
console.log(new FixedScoringPolicy().choose());

class GenericTextBase<T> {
    equal(left: T, right: T): boolean {
        return (left as string).toLowerCase() === (right as string).toLowerCase();
    }
}
class GenericTextComparer extends GenericTextBase<string> {
    override equal(left: string, right: string): boolean {
        return super.equal(left.trim(), right.trim());
    }
}
const genericComparer = new GenericTextComparer();
console.log(genericComparer.equal(" A ", "a"), genericComparer.equal("a", "ab"));

interface CompareOptions { ignoreCase: boolean; }
class OptionTextBase {
    equal(left: string, right: string, options: CompareOptions): boolean {
        return options.ignoreCase ? left.toLowerCase() === right.toLowerCase() : left === right;
    }
}
class OptionTextComparer extends OptionTextBase {
    override equal(left: string, right: string, options: CompareOptions): boolean {
        return super.equal(left.trim(), right.trim(), options);
    }
}
const optionComparers: OptionTextComparer[] = [new OptionTextComparer()];
console.log(optionComparers[0].equal(" A ", "a", { ignoreCase: true }),
    optionComparers[0].equal(" A ", "a", { ignoreCase: false }));
try { optionComparers[1].equal(argumentEffect(), "a", { ignoreCase: true }); }
catch { console.log("missing comparer"); }

interface MatchOptions { ignoreCase?: boolean; strict?: boolean; compare?: () => boolean; }
class AbsentOptionBase {
    same(left: string, right: string, options: MatchOptions): boolean {
        if (options.compare) return options.compare();
        return options.ignoreCase ? left.toLowerCase() === right.toLowerCase() :
            left === right && !options.strict;
    }
}
class AbsentOptionMatcher extends AbsentOptionBase {
    override same(left: string, right: string, options: MatchOptions): boolean {
        return super.same(left.trim(), right.trim(), options);
    }
}
function optionEffect(): boolean {
    console.log("option value");
    return true;
}
const absentOptionMatcher = new AbsentOptionMatcher();
console.log(absentOptionMatcher.same(" A ", "a", { ignoreCase: optionEffect() }),
    absentOptionMatcher.same(" a ", "a", { strict: true }),
    absentOptionMatcher.same(" a ", "a", {}));

class EmptyOptionBase {
    empty(options: MatchOptions): boolean { return options.compare ? options.compare() : true; }
}
class EmptyOptionMatcher extends EmptyOptionBase {
    override empty(options: MatchOptions): boolean { return super.empty(options); }
}
console.log(new EmptyOptionMatcher().empty({}));

class GenericArrayFilter<T> {
    clean(values: T[]): T[] {
        const result: T[] = [];
        for (let index = 0; index < values.length; ++index) {
            if (values[index]) result.push(values[index]);
        }
        return result;
    }
}
class SparseStringFilter extends GenericArrayFilter<string | undefined> {
    input(): (string | undefined)[] { return [, "a", undefined, "", , "b"]; }
    run(): string { return this.clean(this.input()).join(","); }
}
const arrayFilter = new SparseStringFilter();
const sparseInput: (string | undefined)[] = [, "", "a", undefined, , "b"];
const filtered = arrayFilter.clean(sparseInput);
filtered[0] = "new";
console.log(arrayFilter.run(), filtered.join(","), sparseInput.join(","), sparseInput.length);

class ScalarResultBase<T> {
    passthrough(value: T): T { return value as unknown as T; }
}
class StringResult extends ScalarResultBase<string> {
    forward(value: string): unknown {
        return super.passthrough(value) as unknown;
    }
}
const scalarResult = new StringResult();
const absentString = new Array<string>(1);
console.log(scalarResult.forward("text"), scalarResult.forward(absentString[0]),
    scalarResult.passthrough(""));

class ForwardedScalarBase<T> {
    cast(value: T): T { return value as unknown as T; }
    text(value: T): string {
        const converted = this.cast(value);
        return (converted as unknown as string).toUpperCase();
    }
    missing(value: T): boolean {
        const converted = this.cast(value);
        return converted === undefined;
    }
}
class ForwardedString extends ForwardedScalarBase<string> {}
const forwardedString = new ForwardedString();
const holes = new Array<string>(1);
console.log(forwardedString.text("abc"), forwardedString.missing(holes[0]), forwardedString.missing(""));

interface DefaultMatchOptions { ignoreCase?: boolean; }
class DefaultComparerBase {
    equal(left: string, right: string, options: DefaultMatchOptions = {}): boolean {
        return options.ignoreCase ? left.toLowerCase() === right.toLowerCase() : left === right;
    }
}
class DefaultComparer extends DefaultComparerBase {
    override equal(left: string, right: string, options: DefaultMatchOptions = {}): boolean {
        return super.equal(left.trim(), right.trim(), options);
    }
    testBaseDefault(): boolean { return super.equal("a", "a"); }
}
const defaultComparer = new DefaultComparer();
console.log(defaultComparer.equal(" A ", "a"), defaultComparer.equal(" A ", "a", { ignoreCase: true }),
    defaultComparer.equal(" A ", "a", undefined), defaultComparer.testBaseDefault());
console.log(defaultComparer.equal(" A ", "a", void optionEffect()));

class FreshMethodOptionsCounter {
    count(options: { count?: number } = {}): number {
        options.count = (options.count ?? 0) + 1;
        return options.count;
    }
}
const freshMethodOptionsCounter = new FreshMethodOptionsCounter();
const freshCountOptions = { count: 8 };
console.log(freshMethodOptionsCounter.count(), freshMethodOptionsCounter.count(),
    freshMethodOptionsCounter.count(freshCountOptions), freshMethodOptionsCounter.count(freshCountOptions));

interface MethodMatch { count: number; equal: boolean; }
class RecordResultBase {
    result(count: number, equal: boolean): MethodMatch {
        if (equal) return { count, equal: true };
        return { count: count + 1, equal: false };
    }
}
class RecordResultDerived extends RecordResultBase {
    override result(count: number, equal: boolean): MethodMatch {
        return super.result(count, equal);
    }
}
const recordResultReader = new RecordResultDerived();
const firstMethodRecord = recordResultReader.result(3, true);
const secondMethodRecord = recordResultReader.result(3, false);
const thirdMethodRecord = recordResultReader.result(3, true);
firstMethodRecord.count = 6;
console.log(firstMethodRecord.count, secondMethodRecord.count, thirdMethodRecord.count,
    firstMethodRecord.equal, secondMethodRecord.equal, firstMethodRecord === thirdMethodRecord);

class OptionalRecordBase {
    count(previous?: { count: number }): number {
        if (previous) return previous.count + 1;
        return 1;
    }
}
class OptionalRecordDerived extends OptionalRecordBase {
    countEmpty(): number { return super.count(); }
}
const optionalRecordReader = new OptionalRecordDerived();
const previousMethodRecord = { count: 10 };
console.log(optionalRecordReader.countEmpty(), optionalRecordReader.count(previousMethodRecord),
    optionalRecordReader.count(undefined));

function checkGetterGuard(value: number): boolean {
    console.log("getter guard", value);
    if (value < 0) throw new Error("guard");
    return true;
}
class DisabledGetterBranch {
    get useCallback(): boolean { return false; }
    run(value: number): number {
        if (checkGetterGuard(value) && this.useCallback) {
            return [1].map(function (item: number): number { return value + item; })[0];
        }
        return value + 2;
    }
    join(words: string[]): string { return words.join(""); }
    runWords(prefix: string): string {
        if (this.useCallback) {
            return this.join(["x"].map(function (word: string): string { return prefix + word; }));
        }
        return this.join(["a", "b"]);
    }
}
const disabledGetterBranch = new DisabledGetterBranch();
console.log(disabledGetterBranch.run(4));
try { disabledGetterBranch.run(-1); } catch { console.log("getter guard threw"); }
console.log(disabledGetterBranch.runWords("unused"));

class AlwaysTakenGetterBranch {
    get enabled(): boolean { return true; }
    run(value: number): number {
        if (checkGetterGuard(value) || this.enabled) return value + 3;
        else return [1].map(function (item: number): number { return value + item; })[0];
    }
}
console.log(new AlwaysTakenGetterBranch().run(4));

function literalDeadCallback(value: number): number {
    if (false) return [1].map(function (item: number): number { return value + item; })[0];
    return value + 3;
}
console.log(literalDeadCallback(4));

class ChunkCounter {
    private count: number = 0;

    push(bytes: Uint8Array, final: boolean): void {
        this.count += bytes.length;
        if (!final) this.push(new Uint8Array(0), true);
    }

    total(): number { return this.count; }
}

const chunkCounter = new ChunkCounter();
const countedBytes = new Uint8Array(7);
chunkCounter.push(countedBytes, false);
chunkCounter.push(countedBytes.subarray(2, 5), true);
console.log(chunkCounter.total());
