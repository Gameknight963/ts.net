export {};

const lines: string[] = ["first", , "last"] as string[];
const mapped = lines.map((line, index): string => (console.log(index), line + "!"));
console.log(mapped.length, mapped.join("|"));
