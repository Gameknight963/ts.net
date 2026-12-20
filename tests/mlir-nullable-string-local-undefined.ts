function maybeUndefined(): string {
  let current: string | null | undefined = undefined;
  if (current == null) current = "word";
  return current;
}

console.log(maybeUndefined());
