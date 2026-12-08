export {};

const callbacks: (() => number)[] = [() => 4];
console.log(callbacks[0]());
callbacks[1]();
