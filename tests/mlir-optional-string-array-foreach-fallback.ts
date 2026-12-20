function run(): void {
  let parts: string[];
  parts = ["first", "second"];
  const callback = (part: string): void => console.log(part);
  parts.forEach(callback);
}

run();
