type CounterState = { value: number };

function makeLocalCounter(initial: number): () => number {
    const state: CounterState = { value: initial };
    return (): number => ++state.value;
}

function makeSharedDecrementer(state: CounterState): () => number {
    return (): number => state.value--;
}

const localCounter = makeLocalCounter(0);
const sharedState: CounterState = { value: 10 };
const decrement = makeSharedDecrementer(sharedState);
console.log(localCounter(), localCounter(), decrement(), sharedState.value, decrement(), sharedState.value);
