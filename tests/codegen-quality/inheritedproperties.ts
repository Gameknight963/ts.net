export {};

const prototype = { inherited: 7 };
const values: any[] = [];
for (let i = 0; i < 1000; i++) {
    const value: any = Object.create(prototype);
    value.first = i;
    value.second = 2;
    value.third = 3;
    values.push(value);
}

function work(): number {
    let total = 0;
    for (let repeat = 0; repeat < 100; repeat++) {
        for (let i = 0; i < values.length; i++)
            total += values[i]["inherited"] as number;
    }
    return total;
}

console.log(work());
