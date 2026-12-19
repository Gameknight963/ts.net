type Options = { callback: (value: number) => void };
function run(offset: number): void {
  const options: Options = { callback: (value: number): void => { console.log(value); } };
  options.callback = (value: number): void => { console.log(offset + value); };
  options.callback(2);
}
run(3);
