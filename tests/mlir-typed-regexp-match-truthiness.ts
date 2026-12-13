export {};

function hasOnlyWindowsEndings(text: string): boolean {
    return text.includes("\r\n") && !text.startsWith("\n") && !text.match(/[^\r]\n/);
}

function show(text: string): string {
    if (text.match(/^(A)/i)) return "yes";
    return "no";
}

function name(text: string): string {
    const header = /^Name: (.+)$/.exec(text);
    return header ? header[1] : "";
}

console.log(hasOnlyWindowsEndings("a\r\nb\r\n"), hasOnlyWindowsEndings("a\r\nb\n"));
console.log(show("abc"), show("bcd"), name("Name: sample"));
