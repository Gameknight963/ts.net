type Options = { callback: (value: number) => void };

function invoke(options: Options, value: number): void {
  options.callback(value);
}

function print(value: number): void { console.log("print", value); }

const first: Options = { callback: print };
const second: Options = { callback: print };
invoke(first, 1);
print(2);
invoke(second, 3);
