export {};

interface Entry { size: number }

function measure(input: string | Entry): number {
    if (typeof input === "string") return input.length;
    return input.size;
}

function choose(asText: boolean): string | Entry {
    return asText ? "union" : { size: 12 };
}

console.log(measure("direct"), measure({ size: 9 }));
console.log(measure(choose(true)), measure(choose(false)));
