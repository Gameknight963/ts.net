export {};

const callbacks: (() => number)[] = [() => 3];
function escaped(): (() => number)[] { return callbacks; }
const same = escaped();
console.log(same[0]());
same.push(() => 9);
console.log(callbacks[1]());
