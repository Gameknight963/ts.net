export {};

function fallback(label: string): string {
    console.log("default", label);
    return "missing";
}

function capture(input: string): string {
    const match = /^(a)?()b$/.exec(input);
    try {
        const [] = match!;
        const [whole, maybe = fallback(whole), empty = fallback("empty"), , pastEnd = fallback("end")] = match!;
        console.log(whole, maybe, empty.length, pastEnd);
    } catch {
        console.log("no match");
    }
    return input;
}

capture("ab");
capture("b");
capture("x");

function search(input: string): string {
    const match = input.match(/(a)/);
    if (!match) return "no match";
    let [, letter] = match;
    letter += "!";
    return letter;
}

console.log(search("ba"), search("x"));
