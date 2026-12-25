export {};

function throughError(value: Error): Error { return value; }

const typed: TypeError = new TypeError("typed message");
const returned: Error = throughError(typed);
console.log(typed.name, typed.message, typed instanceof Error, typed instanceof TypeError, typed instanceof RangeError);
console.log(returned.name, returned.message, returned instanceof Error, returned instanceof TypeError, returned instanceof RangeError);

const plain: Error = new Error("plain message");
console.log(plain.name, plain.message, plain instanceof Error, plain instanceof TypeError);

const range: RangeError = new RangeError("range message");
console.log(range.name, range.message, range instanceof Error, range instanceof TypeError, range instanceof RangeError);
