interface Pair { first: number; second: number }

function sum(value: Pair): number {
    const copy: Pair = { ...value };
    return copy.first + copy.second;
}

console.log(sum({ first: 1, second: 2 }), sum({ second: 3, first: 4 }));
