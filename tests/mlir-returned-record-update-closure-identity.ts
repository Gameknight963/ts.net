type CounterState = { value: number };

function makeCounter(state: CounterState): () => number {
    return (): number => ++state.value;
}

const state: CounterState = { value: 4 };
const first = makeCounter(state);
const second = makeCounter(state);
console.log(first === second, first(), second(), state.value);
