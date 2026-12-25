function format(value: unknown): string {
  return String(value);
}

console.log(format("text"), format(42), format(null), format(undefined));
