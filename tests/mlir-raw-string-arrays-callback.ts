export {};

const source: string[] = ["a", "b"];
const seen: string[] = [];
const mapped: string[] = source.map((value: string, index: number): string => {
    seen.push(value + index);
    if (index === 0) source.push("c");
    return value + "!";
});
console.log(mapped.join(","), source.join(","), seen.join(","));
