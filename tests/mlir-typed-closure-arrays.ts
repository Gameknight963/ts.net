export {};

function run(): number {
    const callbacks: (() => number)[] = [() => 12];
    for (let i = 0; i < 3; i++) callbacks.push(() => i);
    for (let i = 0; i < 2; i++) callbacks.push(() => 10 - i, () => 20 + i);
    console.log(callbacks[-0]());
    console.log(callbacks[1]());
    console.log(callbacks[2]());
    console.log(callbacks[3]());
    console.log(callbacks[4]());
    console.log(callbacks[5]());
    console.log(callbacks[6]());
    console.log(callbacks[7]());

    try {
        callbacks[1.5]();
    } catch {
        console.log("fractional index");
    }
    try {
        callbacks[0 / 0]();
    } catch {
        console.log("NaN index");
    }
    try {
        callbacks[callbacks.length]();
    } catch {
        console.log("outside the array");
    }
    console.log(callbacks.push(() => -0, () => 0 / 0));
    console.log(1 / callbacks[8]());
    console.log(callbacks[9]());
    return callbacks.length;
}

console.log(run());

function sumEmpty(): number {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 0; i++) callbacks.push(() => i);
    let sum = -0;
    for (let i = 0; i < callbacks.length; i++) sum += callbacks[i]();
    return sum;
}
console.log(1 / sumEmpty());
