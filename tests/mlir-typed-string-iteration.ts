export {};

function grow(): number {
    const words: string[] = new Array<string>(3);
    words[0] = "a";
    words[2] = "";
    let total: number = 0;
    scan: for (let word of words) {
        console.log("field", word);
        if (word === "a") words.push("bb");
        if (undefined === word) continue scan;
        word += "!";
        total += word.length;
    }
    return total;
}

function shrink(): number {
    const words: string[] = ["first", "second"];
    let count: number = 0;
    for (const word of words) {
        count += word.length;
        words.pop();
    }
    return count;
}

function index(value: number): number {
    console.log("row index", value);
    return value;
}

function rows(): number {
    const values: string[][] = [];
    values.push(["one", "two"]);
    const present: string[] = values[index(0)];
    let total: number = 0;
    for (const field of present) {
        total += field.length;
        break;
    }
    try {
        for (const field of values[index(99)]) console.log("unexpected", field);
    } catch {
        console.log("missing array");
    }
    return total;
}

function wide(): number {
    const fields: string[] = new Array<string>(4294967295);
    for (const field of fields) return field === undefined ? 1 : 2;
    return 0;
}

console.log(grow(), shrink(), rows());
console.log("wide array", wide());

function appendStrings(): void {
    const input: string[] = ["a", "b", "c"];
    const output: string[] = ["prefix"];
    const first: number = 1;
    const end: number = 3;
    for (let i: number = first; i < end; ++i) output.push(input[i]);
    for (let i: number = 2; i < input.length; ++i) output.push(input[i]);
    for (let i: number = 3; i < input.length; ++i) output.push(input[i]);
    console.log(output.join("|"));

    for (let i: number = 1; i < 5; ++i) input.push(input[i]);
    console.log(input.join("|"));

    input[0.5] = "half";
    for (let i: number = 0.5; i < 2.5; ++i) output.push(input[i]);
    const last: number = input.length - 1;
    const beyond: number = input.length + 2;
    for (let i: number = last; i < beyond; ++i) output.push(input[i]);
    console.log(output.join("|"), output.length);

    const sparse: string[] = ["near"];
    sparse[10000] = "far";
    for (let i: number = 9999; i < 10002; ++i) output.push(sparse[i]);
    console.log(output.join("|"), output.length);
    const wide: string[] = new Array<string>(10000);
    for (let i: number = 0; i < 2; ++i) wide.push(input[i]);
    console.log(wide.length, wide[10000], wide[10001]);
}
appendStrings();

function appendNonEmpty(): void {
    const filtered: string[] = ["prefix"];
    const withHoles: string[] = new Array<string>(4);
    withHoles[1] = "";
    withHoles[2] = "dense";
    for (let i = 0; i < withHoles.length; ++i) {
        if (withHoles[i]) filtered.push(withHoles[i]);
    }
    withHoles[0.5] = "fractional";
    for (let i = 0.5; i < 2.5; ++i) {
        if (withHoles[i]) filtered.push(withHoles[i]);
    }
    withHoles[10000] = "sparse";
    for (let i = 9999; i < 10002; ++i) {
        if (withHoles[i]) filtered.push(withHoles[i]);
    }
    const empty: string[] = ["", ""];
    for (let i = 0; i < empty.length; ++i) {
        if (empty[i]) filtered.push(empty[i]);
    }
    for (let i = 0; i < 2; ++i) {
        if (filtered[i]) filtered.push(filtered[i]);
    }
    console.log(filtered.join("|"), filtered.length);
}
appendNonEmpty();
