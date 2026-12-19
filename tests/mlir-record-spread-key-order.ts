interface Pair { first: number; second: number }

function copy(value: Pair): Pair {
    return { ...value };
}

console.log(Object.keys(copy({ first: 1, second: 2 })).join(","));
console.log(Object.keys(copy({ second: 3, first: 4 })).join(","));
