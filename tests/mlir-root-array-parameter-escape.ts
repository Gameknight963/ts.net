function first(items: readonly string[]): string {
  return items[0];
}

const callbacks = [first];
console.log(callbacks[0](['ready']));
