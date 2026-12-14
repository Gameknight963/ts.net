export {};

function edit(first: RegExpExecArray, second: RegExpExecArray): string {
    second[0] = "helper";
    return first[0];
}

function rewrite(text: string): void {
    const cap = /(a)/.exec(text)!;
    cap[0] = "caller";
    console.log(edit(cap, cap), cap[0]);
}
rewrite("a");
