export {};

function lookup(input: string): string[] {
    return input.split(",").map((line: string): string => {
        if (line === "keep") return line;
        return line.split("")[90];
    });
}

const result = lookup("keep,missing");
console.log(result.join("|"), 1 in result, result[1] === undefined);
