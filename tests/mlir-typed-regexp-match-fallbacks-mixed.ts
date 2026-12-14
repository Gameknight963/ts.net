export {};

const primary = /a/g;
const secondary = /b/g;

function fallback(text: string): string {
    console.log("second argument", text);
    return text;
}

function scan(text: string): string {
    primary.lastIndex = 0;
    secondary.lastIndex = 0;
    const match = primary.exec(text) || [fallback(text)];
    if (!match) return "no match";
    return match[0] + ":" + primary.lastIndex + ":" + secondary.lastIndex;
}

console.log(scan("aa"), scan("bb"), scan("zz"));
