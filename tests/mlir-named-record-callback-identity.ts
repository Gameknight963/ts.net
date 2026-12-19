type Options = { callback: (value: number) => void };
function print(value: number): void { console.log(value); }
const options: Options = { callback: print };
console.log(options.callback === print);
options.callback(5);
