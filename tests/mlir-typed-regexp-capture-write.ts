export {};

function replacement(): string {
    console.log("replacement");
    return "changed";
}

function rewrite(input: string): string {
    const match = /^(a)?b/.exec(input)!;
    try {
        match[0] = replacement();
        console.log(match[0], match[0].length, match.length);
        match[0] = match[0] + "!";
        console.log(match[0]);
        match[0] = match[1];
        console.log(match[0] === undefined, match?.[0], match[1]);
    } catch {
        console.log("no match");
    }
    return input;
}

rewrite("ab");
rewrite("b");
rewrite("x");

function repeat(): number {
    let match;
    for (let i = 0; i < 2; i++) {
        if (match = /a/.exec("a")) {
            console.log(match[0]);
            match[0] = "changed";
        }
    }
    return 2;
}

repeat();
