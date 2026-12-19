type Entry = { kind: string; text: string };

class Scanner {
  scan(values: Entry[]): boolean {
    return values.some((entry: Entry): boolean => {
      entry.text = "changed";
      return entry.text.length > 1;
    });
  }
}

console.log(new Scanner().scan([{ kind: "space", text: "\n" }]));
