function makeUpdater(state: any): (amount: number) => number {
    return (amount: number): number => state.value += amount;
}

const state = { value: 2 };
const update = makeUpdater(state);
console.log(update(3), state.value, update(-1), state.value);
