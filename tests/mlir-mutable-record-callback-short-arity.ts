type Options = { callback: (value: number) => void };
const options: Options = { callback: (value: number): void => { console.log("before", value); } };
options.callback = (): void => { console.log("after"); };
options.callback(5);
