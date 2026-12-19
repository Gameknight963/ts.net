interface Value { count: number }

function copy(value: Value): Value {
    return { ...value, count: 5 };
}

let reads = 0;
const value: Value = { get count(): number { reads++; return 2; } };
console.log(copy(value).count, reads);
