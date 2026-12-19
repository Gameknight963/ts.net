type CounterState = { value: number };

function makeLocalCounter(initial: number): () => number {
    const state: CounterState = { value: initial };
    return (): number => ++state.value;
}

function makeSharedDecrementer(state: CounterState): () => number {
    return (): number => state.value--;
}

function makeAdder(state: CounterState): (amount: number) => number {
    return (amount: number): number => state.value += amount;
}

function makeExplicitAdder(state: CounterState): (amount: number) => number {
    return (amount: number): number => state.value = state.value + amount;
}

function makeSetter(state: CounterState): (value: number) => number {
    return (value: number): number => state.value = value;
}

const localCounter = makeLocalCounter(0);
const sharedState: CounterState = { value: 10 };
const decrement = makeSharedDecrementer(sharedState);
const add = makeAdder(sharedState);
const explicitAdd = makeExplicitAdder(sharedState);
const set = makeSetter(sharedState);
console.log(localCounter(), localCounter(), decrement(), sharedState.value,
    decrement(), sharedState.value, add(3), sharedState.value,
    explicitAdd(2), sharedState.value, set(20), sharedState.value);
