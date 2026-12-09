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
    const fields: string[] = new Array<string>(4294967294);
    for (const field of fields) return field === undefined ? 1 : 2;
    return 0;
}

console.log(grow(), shrink(), rows());
console.log("wide array", wide());
