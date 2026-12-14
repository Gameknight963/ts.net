export {};

function render(cap: RegExpExecArray | null, before: string, prefix: string): string {
    if (!cap) return prefix + ":none";
    return prefix + ":" + before + ":" + cap[0] + ":" + cap[1] + ":" + cap.length;
}

function forward(cap: RegExpExecArray | null, before: string, prefix: string): string {
    return render(cap, before, prefix);
}

function rewrite(text: string, edit: boolean): string {
    const cap = /(a)(b)?/.exec(text);
    if (!cap) return forward(cap, "", "missing");
    if (edit) {
        cap[4] = cap[2];
        return forward(cap, cap[0], cap[0] = "edited");
    }
    return forward(cap, cap[0], "plain");
}

function plain(text: string): string {
    const cap = /(a)/.exec(text);
    return forward(cap, "other caller", "plain");
}

console.log(rewrite("ab", true), rewrite("a", false), rewrite("z", true), plain("a"));
