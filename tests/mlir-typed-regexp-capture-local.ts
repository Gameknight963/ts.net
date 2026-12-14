export {};

function tag(text: string): string {
    return "<" + text + ">";
}

function render(value: string): string {
    const capture = value.match(/^([a-z]*)[0-9]/)?.[1];
    if (!capture) return capture === undefined ? "missing" : "empty";
    return tag(capture);
}

console.log(render("abc1"), render("1"), render("!"));
