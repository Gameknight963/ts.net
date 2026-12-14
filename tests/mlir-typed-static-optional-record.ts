export {};

type FormatOptions = { separator: string };

class Formatter {
    static format(words: string[], options?: FormatOptions): string {
        return words.join(options ? options.separator : ",");
    }
}

const format = Formatter.format;
const words: string[] = ["one", "two"];
console.log(Formatter.format(words), Formatter.format(words, { separator: "|" }));
console.log(format(words, undefined), format(words, { separator: "-" }), format(words));
