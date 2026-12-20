function fromAny(value: any): number {
  let current: string | null = null;
  current = value;
  if (current != null) return current.length;
  return -1;
}

console.log(fromAny("word"));
