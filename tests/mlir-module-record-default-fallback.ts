const defaults = { enabled: false };

function read(options: { enabled: boolean } = defaults): boolean {
  return options.enabled;
}

console.log(read());
console.log(read({ enabled: true }));
