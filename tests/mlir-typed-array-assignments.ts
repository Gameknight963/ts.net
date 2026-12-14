export {};

function select(seed: Uint16Array, flag: boolean): Uint16Array {
    let output: Uint16Array;
    if (flag) {
        output = seed;
        output[0] = 257;
    } else {
        output = new Uint16Array(3);
        output[0] = 65537;
    }
    return output;
}

function create(flag: boolean): Int32Array {
    if (flag) return new Int32Array(2);
    return new Int32Array(3);
}

function incrementAt(input: Uint8Array, words: Uint16Array): number {
    ++words[input[0] - 1];
    return words[0];
}

const seed = new Uint16Array(2);
const fresh = select(seed, false);
const shared = select(seed, true);
seed[1] = 9;
console.log(fresh[0], fresh.length, shared[0], shared[1], shared.length);
const signed = create(false);
signed[1] = 4294967295;
console.log(create(true).length, signed.length, signed[1]);
console.log(incrementAt(new Uint8Array([1]), shared));

let selectionEffects = 0;
function choose(flag: boolean, first: Uint16Array, second: Uint16Array): Uint16Array {
    selectionEffects++;
    return flag ? first : second;
}
const selected = choose(true, seed, fresh);
selected[0] = 13;

function makeBranch(length: number): Uint16Array {
    selectionEffects += length;
    return new Uint16Array(length);
}
function selectBranch(): boolean {
    selectionEffects++;
    return false;
}
const branch = selectBranch() ? makeBranch(10) : makeBranch(2);
console.log(seed[0], fresh[0], branch.length, selectionEffects);

let allocations = 0;
function allocateOutput(): Uint8Array {
    allocations++;
    return new Uint8Array([7, 9]);
}
function outputOr(value?: Uint8Array): Uint8Array {
    return value || allocateOutput();
}
function outputNullish(value?: Uint16Array): Uint16Array {
    return value ?? new Uint16Array([513]);
}
const emptyOutput = outputOr(new Uint8Array(0));
const sourceOutput = new Uint8Array([17]);
const selectedOutput = outputOr(sourceOutput);
selectedOutput[0] = 21;
const firstOutput = outputOr();
const secondOutput = outputOr(undefined);
firstOutput[0] = 31;
console.log(emptyOutput.length, sourceOutput[0], secondOutput[0], allocations);
console.log(outputNullish()[0], outputNullish(new Uint16Array([3]))[0]);

let order = "";
function makeDefault(label: string): Uint8Array {
    order += label;
    return new Uint8Array([5]);
}
function withDefaults(first: Uint8Array = makeDefault("a"), second: Uint8Array = makeDefault("b")): Uint8Array {
    first[0] += second[0];
    return first;
}
const defaultOutput = withDefaults(undefined, makeDefault("x"));
const bothDefaults = withDefaults();
const provided = new Uint8Array([20]);
withDefaults(provided);
console.log(defaultOutput[0], bothDefaults[0], provided[0], order);

function guardedOutput(early: boolean, buffer?: Uint8Array): Uint8Array {
    if (early) return buffer || new Uint8Array(0);
    const missing = !buffer;
    if (missing) buffer = new Uint8Array(1);
    buffer![0] = 37;
    return buffer!;
}
function onlyPresent(buffer?: Uint8Array): Uint8Array {
    if (!buffer) return new Uint8Array([42]);
    buffer[0]++;
    return buffer;
}
const destination = new Uint8Array([5]);
console.log(guardedOutput(true).length, guardedOutput(false)[0], guardedOutput(false, destination)[0], destination[0]);
console.log(onlyPresent()[0], onlyPresent(destination)[0], destination[0]);

function compareUndefined(buffer?: Uint16Array): Uint16Array {
    const missing = undefined === buffer;
    if (missing) buffer = new Uint16Array([45]);
    return buffer!;
}
function suppliedLength(buffer?: Uint16Array): number {
    if (buffer !== undefined) return buffer.length;
    return 9;
}
const emptyWords = new Uint16Array(0);
console.log(compareUndefined()[0], compareUndefined(emptyWords).length, suppliedLength(), suppliedLength(emptyWords));

function dictionaryLength(dictionary?: Uint8Array): number {
    return dictionary ? dictionary.length : 7;
}
function inverseLength(dictionary?: Uint8Array): number {
    return !dictionary ? 8 : dictionary.length;
}
let sizeChecks = 0;
function checkSize(length: number): boolean {
    sizeChecks++;
    return length > 0;
}
function guardedAnd(dictionary?: Uint8Array): boolean {
    return dictionary !== undefined && checkSize(dictionary.length);
}
function guardedOr(dictionary?: Uint8Array): boolean {
    return dictionary === undefined || checkSize(dictionary.length);
}
console.log(dictionaryLength(), dictionaryLength(emptyOutput), inverseLength(), inverseLength(sourceOutput));
console.log(guardedAnd(), guardedAnd(emptyOutput), guardedOr(), guardedOr(sourceOutput), sizeChecks);

function assignInSequence(first: boolean): number {
    const a = new Uint8Array([2, 3]);
    const b = new Uint8Array([4, 5]);
    let left: Uint8Array, right: Uint8Array;
    if (first) left = a, console.log(left[0]), right = b;
    else left = b, console.log(left[0]), right = a;
    const selected = (left[1] = 9, right);
    selected[0] = 7;
    return 100 * left[0] + right[1] + a[0] + b[0];
}
console.log(assignInSequence(true), assignInSequence(false));

function replaceParameter(input: Uint8Array, replace: boolean): number {
    if (replace) {
        const next = new Uint8Array(1);
        next[0] = input[0] + 20;
        input = next;
    }
    input[0]++;
    return input[0];
}
const originalParameter = new Uint8Array([7]);
console.log(replaceParameter(originalParameter, true), originalParameter[0]);
console.log(replaceParameter(originalParameter, false), originalParameter[0]);

const searchValues: number[] = [2, 5, 8, 5, -0, NaN];
searchValues[-1] = 9;
console.log(searchValues.indexOf(5), searchValues.indexOf(5, -3.8), searchValues.indexOf(5, 1.8));
console.log(searchValues.indexOf(5, -Infinity), searchValues.indexOf(5, Infinity), searchValues.indexOf(5, NaN));
console.log(searchValues.indexOf(NaN), searchValues.indexOf(0), searchValues.indexOf(9));
console.log(searchValues.indexOf(42, (searchValues.push(42), 0)));

function searchWithNumericLocals(offset: number): number {
    const values: number[] = [0, 5, 8, 5];
    const inferredSearchValue: any = values[offset];
    const inferredSearchStart: any = values[0];
    return values.indexOf(inferredSearchValue, inferredSearchStart);
}
console.log(searchWithNumericLocals(1));

const sparseSearch: number[] = new Array<number>(70_000);
const missingSearchValue: number = sparseSearch[1]!;
sparseSearch[69_999] = missingSearchValue;
sparseSearch[45_000] = 3;
console.log(sparseSearch.indexOf(missingSearchValue), sparseSearch.indexOf(3), sparseSearch.indexOf(5));

const filledSearch: number[] = new Array<number>(70_000).fill(5);
filledSearch[70_001] = 8;
filledSearch.copyWithin(0, 70_000, 70_001);
console.log(filledSearch.indexOf(5), filledSearch.indexOf(8), filledSearch.indexOf(missingSearchValue));

let wordKeyReads = 0;
function wordKey(value: number): number {
    wordKeyReads++;
    return value;
}
function updateWordCounters(): void {
    const counters = new Uint16Array([65535, 0]);
    counters[wordKey(-0)]++;
    --counters[wordKey(1)];
    const prefix = ++counters[1];
    const postfix = counters[0]--;
    counters[0] = 0;
    --counters[0];
    const wrappedDown = counters[0];
    ++counters[-0];
    ++counters[wordKey(0.5)];
    ++counters[wordKey(-1)];
    ++counters[wordKey(NaN)];
    ++counters[wordKey(Infinity)];
    ++counters[wordKey(2)];
    console.log(prefix, postfix, wrappedDown, counters[0], counters[1], wordKeyReads);
}
function countBytes(): void {
    const input = new Uint8Array([0]);
    const counts = new Uint16Array(1);
    for (let index = 0; index < 2; index++) {
        ++counts[input[index]];
    }
    console.log(counts[0]);
}
updateWordCounters();
countBytes();
