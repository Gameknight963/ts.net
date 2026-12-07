export {};

function addCallback(callbacks: (() => number)[]): void {
    callbacks.push(() => 20);
}

function run(): number {
    const callbacks: (() => number)[] = [];
    let counter = 1;
    callbacks.push(() => counter);
    counter++;
    addCallback(callbacks);
    return callbacks[0]() + callbacks[1]();
}

console.log(run());
