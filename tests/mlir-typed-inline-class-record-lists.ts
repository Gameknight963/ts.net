type Entry = { kind: string; text: string };

class Scanner {
  scan(values: Entry[]): boolean {
    const spaces = values.filter((entry: Entry): boolean => entry.kind === "space");
    return spaces.length > 0 && spaces.some((entry: Entry): boolean => entry.text.length > 1);
  }

  all(values: Entry[]): boolean {
    return values.every((entry: Entry): boolean => entry.text.length > 0);
  }
}

console.log(new Scanner().scan([{ kind: "space", text: "\n\n" }]));
console.log(new Scanner().scan([{ kind: "word", text: "hello" }]));
console.log(new Scanner().scan([
  { kind: "space", text: "\n" },
  { kind: "space", text: "\n\n" },
]));
console.log(new Scanner().all([{ kind: "word", text: "x" }]));
console.log(new Scanner().all([{ kind: "word", text: "" }]));
