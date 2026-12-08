export {};

const Words = Uint16Array;
const owned = new Words(1);
const escaped = { constructor: Words };
const viewed = new escaped.constructor(new ArrayBuffer(2));
viewed[0] = 513;
console.log(escaped.constructor === Words, viewed[0], owned[0]);
