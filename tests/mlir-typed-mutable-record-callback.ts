type Options = { callback: (value: number) => void };

function invoke(options: Options, value: number): void {
  options.callback(value);
}

function first(value: number): void { console.log("first", value); }

const options: Options = { callback: first };
invoke(options, 1);
options.callback = (value: number): void => { console.log("second", value); };
invoke(options, 2);
options.callback = (value: number): void => { console.log("third", value); };
invoke(options, 3);
