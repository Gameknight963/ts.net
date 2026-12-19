interface Pair { 1: number; 2: number }

function sum(value: Pair): number {
    const copy: Pair = { ...value };
    return copy[1] + copy[2];
}

console.log(sum({ 2: 2, 1: 1 }));
