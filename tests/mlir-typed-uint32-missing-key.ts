export {};

const data = new Uint32Array(2);
data[data[99]] = 7;
console.log(data[data[99]], data[0]);
