export {};

class Reader {
    readonly value: number = 5;
    read(): number { return this.value; }
}

const reader = new Reader();
const read = reader.read;
reader.read = (): number => 9;
console.log(read.call(reader));
console.log(reader.read());

class CallbackReader {
    callback: (value: number) => number;

    constructor(callback: (value: number) => number) {
        this.callback = callback;
    }

    read(value: number): number { return this.callback(value); }
}

const callbackReader = new CallbackReader((value: number): number => value + 1);
function replaceCallback(): number {
    callbackReader.callback = (value: number): number => value * 10;
    return 4;
}
console.log(callbackReader.callback(replaceCallback()), callbackReader.read(3));

class VoidListener {
    private readonly callback: (value: number) => void;

    constructor(callback: (value: number) => void) {
        this.callback = callback;
    }

    accept(value: number): number {
        const result: unknown = this.callback(value);
        return result as number;
    }
}

const listener = new VoidListener((value: number): number => value + 20);
console.log(listener.accept(2));

class ByteListener {
    onData: (data: Uint8Array) => number;

    constructor(onData: (data: Uint8Array) => number) {
        this.onData = onData;
    }

    push(data: Uint8Array): number {
        return this.onData(data);
    }
}

const byteListener = new ByteListener((data: Uint8Array): number => data[0]);
const bytes = new Uint8Array([7, 9]);
console.log(byteListener.push(bytes));
byteListener.onData = (data: Uint8Array): number => ++data[1];
console.log(byteListener.push(bytes), bytes[1]);

class Replaced {
    amount: number = 0;
    constructor(value: number) {
        this.amount = value * 2;
        return { amount: value + 10 };
    }
}

console.log(new Replaced(7).amount);

class OptionalEmitter {
    onData?: (value: number) => void;
    constructor(onData?: (value: number) => void) { this.onData = onData; }
}

const listens = new OptionalEmitter((value: number): void => { console.log(value); });
const ignores = new OptionalEmitter();
function publishUnderOtherGuard(): number {
    if (listens.onData) {
        // @ts-expect-error The presence check is on a different instance.
        ignores.onData(9);
    }
    return 1;
}
try { console.log(publishUnderOtherGuard()); }
catch { console.log("missing callback"); }

class Frame {
    private value: number;
    constructor(options: { size: number }) {
        this.value = (options as { size: number }).size;
    }
    size(): number { return this.value; }
}

const getterOptions = {
    get size(): number { console.log("read option"); return 9; },
};
console.log(new Frame(getterOptions).size());

type FrameHandler = (value: number) => number;
interface ObservedFrameOptions { size?: number; }
let routingCount: number = 0;

class ObservedFrame {
    private size: number;
    private onData?: FrameHandler;

    constructor(options: ObservedFrameOptions, onData?: FrameHandler);
    constructor(onData?: FrameHandler);
    constructor(options?: ObservedFrameOptions | FrameHandler, onData?: FrameHandler) {
        if (typeof options === "function") {
            onData = options;
            routingCount++;
            options = {};
        }
        this.onData = onData;
        this.size = options ? (options.size ?? 2) : 3;
    }

    publish(): number {
        if (this.onData) return this.onData(this.size);
        return this.size;
    }
}

const observed = new ObservedFrame((value: number): number => value + 5);
const plain = new ObservedFrame({ size: 9 });
console.log(observed.publish(), plain.publish(), routingCount);

class PartialDecoder {
    private state!: { index: number };

    constructor(skip: boolean) {
        if (skip) return;
        this.state = { index: 4 };
    }

    read(): number { return this.state.index; }
}

console.log(new PartialDecoder(false).read());
try {
    console.log(new PartialDecoder(true).read());
} catch (error) {
    console.log(error instanceof TypeError);
}

class EarlyDecoder {
    private state: { index: number };

    constructor() {
        this.state = { index: this.read() };
    }

    read(): number { return this.state.index; }
}

try {
    const early = new EarlyDecoder();
    console.log(early.read());
} catch (error) {
    console.log(error instanceof TypeError);
}

class ReturnsValueAsVoid {
    private value = 4;

    run(): void {
        return this.value as unknown as void;
    }
}

console.log(new ReturnsValueAsVoid().run());

class ProtectedCall {
    run(): void {
        try { return; }
        finally { console.log("finally"); }
    }
}

new ProtectedCall().run();

class StatePresence {
    private state: { finished?: boolean };

    constructor() { this.state = {}; }
    finish(): void { this.state.finished = false; }
    hasFlag(): boolean { return "finished" in this.state; }
}

const statePresence = new StatePresence();
console.log(statePresence.hasFlag());
statePresence.finish();
console.log(statePresence.hasFlag());

function bumpState(state: { value: number }): void { state.value = state.value + 1; }

class SharedState {
    private state: { value: number };
    constructor() { this.state = { value: 4 }; }
    bump(): void { bumpState(this.state); }
    read(): number { return this.state.value; }
}

let getterValue = 10;
const accessorState = {
    get value(): number { console.log("read state"); return getterValue; },
    set value(value: number) { getterValue = value; },
};
const sharedState = new SharedState();
sharedState.bump();
bumpState(accessorState);
console.log(sharedState.read(), getterValue);

class ArrayFamilyObserver {
    private state: { table?: Uint16Array };
    constructor() { this.state = {}; }
    install(words: Uint16Array): void { this.state.table = words; }
    first(): number {
        const table = this.state.table;
        return table ? table[0] : -1;
    }
}

const familyObserver = new ArrayFamilyObserver();
familyObserver.install(new Uint8Array([7]) as unknown as Uint16Array);
console.log(familyObserver.first());

class MaybeSubscriber {
    private subscriber?: (value: number) => number;
    constructor(subscriber?: (value: number) => number) { this.subscriber = subscriber; }
    send(value: number): number {
        // @ts-expect-error This fixture intentionally invokes an absent callback.
        return this.subscriber(value);
    }
}

const presentSubscriber = new MaybeSubscriber((value: number): number => value + 2);
const omittedSubscriber = new MaybeSubscriber();
const undefinedSubscriber = new MaybeSubscriber(undefined);
function optionalSubscriber(present: boolean): number {
    return new MaybeSubscriber(present ? (value: number): number => value : undefined).send(7);
}

console.log(presentSubscriber.send(3), optionalSubscriber(true));
try { omittedSubscriber.send(1); } catch (error) { console.log(error instanceof TypeError); }
try { undefinedSubscriber.send(1); } catch (error) { console.log(error instanceof TypeError); }
try { optionalSubscriber(false); } catch (error) { console.log(error instanceof TypeError); }

class EarlySubscriber {
    private subscriber?: (value: number) => number;
    constructor(subscriber?: (value: number) => number) {
        this.send(3);
        this.subscriber = subscriber;
    }
    send(value: number): number {
        // @ts-expect-error The constructor can reach this before the store.
        return this.subscriber(value);
    }
}

try { new EarlySubscriber((value: number): number => value); }
catch (error) { console.log(error instanceof TypeError); }

class RetainedAccessorOptions {
    private options: { size?: number };
    constructor(options?: { size?: number }) { this.options = options || {}; }
    size(): number { return this.options.size ?? 0; }
}

let accessorValue: number = 3;
const accessorOptions = { get size(): number { return ++accessorValue; } };
const retainedAccessor = new RetainedAccessorOptions(accessorOptions);
console.log(accessorValue, retainedAccessor.size(), retainedAccessor.size());

interface NumericReset { value?: number; }
interface BooleanReset { value?: boolean; }

class ConflictingReset {
    private numeric: NumericReset;
    private flag: BooleanReset;
    constructor() {
        this.numeric = { value: 8 };
        this.flag = { value: true };
    }
    clear(): void { this.numeric = this.flag = {} as NumericReset & BooleanReset; }
    write(value: number): void { this.numeric.value = value; }
    hasValue(): boolean { return "value" in this.flag; }
}

const conflictingReset = new ConflictingReset();
console.log(conflictingReset.hasValue());
conflictingReset.clear();
console.log(conflictingReset.hasValue());
conflictingReset.write(4);
console.log(conflictingReset.hasValue());

interface BucketState { size: number; }
function readBucketState(state?: BucketState): number { return state!.size; }

class StateBucket {
    private state: BucketState;
    constructor() { this.state = { size: 7 }; }
    read(): number { return readBucketState(this.state); }
}

console.log(new StateBucket().read());
try { console.log(readBucketState()); }
catch (error) { console.log(error instanceof TypeError); }

interface WindowSource { data?: Uint8Array; }
class WindowWithInvalidGuard {
    private first: WindowSource;
    private second: WindowSource;
    private buffer: Uint8Array;
    constructor() {
        this.first = {};
        this.second = {};
        this.buffer = new Uint8Array(4);
    }
    reset(): void { this.first = this.second = {}; }
    install(data: Uint8Array): void { this.first.data = data; }
    clear(): void { this.first = {}; }
    copyOther(): void {
        if (this.first.data) {
            const tail = this.second.data!.subarray(0);
            this.buffer.set(tail);
        }
    }
    copyAfterClear(): void {
        if (this.first.data) {
            this.clear();
            const tail = this.first.data.subarray(0);
            this.buffer.set(tail);
        }
    }
}

const invalidWindow = new WindowWithInvalidGuard();
invalidWindow.install(new Uint8Array([9]));
try { invalidWindow.copyOther(); } catch (error) { console.log(error instanceof TypeError); }
try { invalidWindow.copyAfterClear(); } catch (error) { console.log(error instanceof TypeError); }

class SuppliedBuffer {
    private options: { values?: Uint8Array };
    constructor(options?: { values?: Uint8Array }) { this.options = options || {}; }
    first(): number {
        const values = this.options.values;
        return values ? values[0] : 0;
    }
}

const suppliedWords = new Uint16Array([700]);
console.log(new SuppliedBuffer({ values: suppliedWords as unknown as Uint8Array }).first());

class ReplacedBuffer {
    private options: { values?: Uint8Array };
    constructor(options?: { values?: Uint8Array }) { this.options = options || {}; }
    replace(values: Uint8Array): void { this.options.values = values; }
    first(): number {
        if (this.options.values) {
            const values = this.options.values.subarray(0);
            return values[0];
        }
        return 0;
    }
}

const initialBacking = new Uint8Array([1, 2, 3]);
const replacedBuffer = new ReplacedBuffer({ values: initialBacking.subarray(1) });
console.log(replacedBuffer.first());
replacedBuffer.replace(initialBacking);
console.log(replacedBuffer.first());

class RetainedOptionsReader {
    private options: { bytes?: Uint8Array };
    constructor(options?: { bytes?: Uint8Array }) { this.options = options || {}; }
    first(): number {
        const bytes = this.options.bytes;
        return bytes ? bytes[0] : 0;
    }
}

class OptionsWriter {
    mark = 1;
    constructor(options?: { bytes?: Uint8Array }) {
        if (options) options.bytes = new Uint8Array([9]);
    }
}

const sharedOptions = { bytes: new Uint8Array([3]) };
const retainer = new RetainedOptionsReader(sharedOptions);
const writer = new OptionsWriter(sharedOptions);
console.log(retainer.first(), writer.mark);

const missingBytes = { bytes: undefined };
const missingReader = new RetainedOptionsReader(missingBytes);
console.log("bytes" in missingBytes, missingReader.first());

function increase(value: number): number { return value + 1; }
function double(value: number): number { return value * 2; }
class ReplacesOwnFunction {
    callback = increase;
    constructor() { this.callback = double; }
}
const replacedFunction = new ReplacesOwnFunction();
console.log(replacedFunction.callback(10), replacedFunction.callback === double);

class StatefulBase {
    count = 0;
    constructor() { ++this.count; }
    read(): number { return this.count; }
}
class StatefulDerived extends StatefulBase {
    override read(): number { return super.read() + 2; }
}
console.log(new StatefulDerived().read());

class SettableScore {
    private inner = 0;
    get score(): number { return this.inner; }
    set score(value: number) { this.inner = value + 1; }
}
const settable = new SettableScore();
settable.score = 4;
console.log(settable.score);

class MixedValueBase<T> {
    equal(left: T, right: T): boolean { return left === right; }
}
class MixedValueComparer extends MixedValueBase<string | number> {
    check(): boolean {
        return this.equal("yes", "yes") && super.equal(7, 7) && !super.equal(7, "7");
    }
}
console.log(new MixedValueComparer().check());

interface InheritedCompareOptions { compare?: () => boolean; }
class InheritedOptionBase {
    check(options: InheritedCompareOptions): boolean {
        return options.compare ? options.compare() : false;
    }
}
class InheritedOptionChecker extends InheritedOptionBase {
    override check(options: InheritedCompareOptions): boolean { return super.check(options); }
}
const inheritedOptionChecker = new InheritedOptionChecker();
Object.defineProperty(Object.prototype, "compare", { value: (): boolean => true, configurable: true });
try { console.log(inheritedOptionChecker.check({})); }
finally { Reflect.deleteProperty(Object.prototype, "compare"); }

class MixedArrayBase<T> {
    echo(values: T[]): T[] { return values; }
}
class MixedArrayCollection extends MixedArrayBase<string | number> {}
const mixedArrayCollection = new MixedArrayCollection();
console.log(mixedArrayCollection.echo(["a"]).join(","), mixedArrayCollection.echo([7]).join(","));

class GenericArrayAppender<T> {
    append(values: T[]): T[] {
        values.push(7 as unknown as T);
        return values;
    }
}
class StringAppender extends GenericArrayAppender<string> {}
console.log(new StringAppender().append(["a"]).join(","));

class MixedScalarResult {
    passthrough<T>(value: T): T { return value as unknown as T; }
}
const mixedScalarResult = new MixedScalarResult();
console.log(mixedScalarResult.passthrough("a"), mixedScalarResult.passthrough(7));

class NullDefaultOptions {
    read(options: { flag?: boolean } = {}): boolean { return !!options.flag; }
}
try { console.log(new NullDefaultOptions().read(null as unknown as { flag?: boolean })); }
catch { console.log("null options"); }

class GetterRecordResult {
    result(): { count: number } {
        return { get count(): number { console.log("read count"); return 3; } };
    }
}
console.log(new GetterRecordResult().result().count);

class NullOptionalRecordMethod {
    read(previous?: { count: number }): number {
        if (previous === null) return -1;
        return previous ? previous.count : 0;
    }
}
const nullOptionalRecordMethod = new NullOptionalRecordMethod();
console.log(nullOptionalRecordMethod.read(), nullOptionalRecordMethod.read({ count: 2 }),
    nullOptionalRecordMethod.read(null as unknown as { count: number }));

class BaseGetterBranch {
    get useCallback(): boolean { return false; }
    run(value: number): number {
        if (value > 0 && this.useCallback) {
            return [1].map(function (item: number): number { return value + item; })[0];
        }
        return value + 2;
    }
}
class EnabledGetterBranch extends BaseGetterBranch {
    override get useCallback(): boolean { return true; }
}
console.log(new EnabledGetterBranch().run(4));
