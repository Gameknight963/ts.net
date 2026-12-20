function sum(values: number[]): number {
    var index;
    let total = 0;
    for (index = 0; index < values.length; index++) {
        total += values[index]!;
    }
    return total;
}

console.log(sum([3, 1, 2]));

function missingSeed(values: number[]): number {
    var index;
    for (index = values[20] >> 1; index < 2; index++) {
        // An out-of-bounds read becomes zero for a numeric bitwise operator.
    }
    return index;
}

console.log(missingSeed([5]));
