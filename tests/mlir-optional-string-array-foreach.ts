function words(useMatch: boolean, text: string): string {
  let parts: string[];
  if (useMatch) parts = text.match(/\w+/g) || [];
  else parts = ["three", "four"];

  let previous: string | null = null;
  const pairs: string[] = [];
  parts.forEach((part: string): void => {
    if (previous !== null) pairs.push(previous + ":" + part);
    previous = part;
  });
  return pairs.join("|");
}

console.log(words(true, "one two"));
console.log(words(false, "ignored"));
console.log(words(true, "!!!"));
