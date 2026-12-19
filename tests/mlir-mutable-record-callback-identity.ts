type Options = { callback: (value: number) => void };
function first(value: number): void { console.log("first", value); }
function second(value: number): void { console.log("second", value); }
const options: Options = { callback: first };
options.callback = second;
console.log(options.callback === second);
options.callback(4);
