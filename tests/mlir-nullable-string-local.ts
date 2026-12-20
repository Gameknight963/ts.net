function collect(parts: string[]): string {
  const result: string[] = [];
  let previous: string | null = null;
  for (const part of parts) {
    if (previous != null) result.push(previous);
    previous = part;
  }
  if (previous !== null) result.push(previous);
  return result.join(",");
}

function reset(part: string): string {
  let previous: string | null = null;
  previous = part;
  let result: string = "";
  if (previous !== null) result = previous;
  previous = null;
  return previous == null ? result : "wrong";
}

console.log(collect(["a", "b", "c"]));
console.log(collect([]));
console.log(reset("word"));
