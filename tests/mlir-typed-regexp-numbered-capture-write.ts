export {};

function replacement(): string {
    console.log("right-hand side");
    return "written";
}

function rewrite(text: string): void {
    const match = /(a)(b)?/.exec(text);
    if (!match) return;
    match[4] = match[2];
    console.log(match.length, match[3] === undefined, match[4] === undefined);
    const assigned = (match[2] = "new capture");
    console.log(assigned, match[2], match[2].length, match[0]);
    match[4294967294] = match[3];
    console.log(match.length, match[4294967294] === undefined);
}

function repeat(): void {
    for (let i: number = 0; i < 2; i++) {
        const match = /(a)/.exec("a")!;
        if (i === 0) match[3] = "first";
        console.log(match.length, match?.[3]);
    }
}

try {
    const missing = /(a)/.exec("b")!;
    missing[2] = replacement();
} catch {
    console.log("missing match");
}

rewrite("a");
rewrite("ab");
repeat();
