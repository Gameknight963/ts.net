const input: string = "|\\|";
const other: { findPipe: RegExp } = { findPipe: /\|/g };
const fromRegex = input.replace(other.findPipe, (match, offset, source) => {
    let escaped = false;
    let cursor = offset;
    while (--cursor >= 0 && source[cursor] === "\\") escaped = !escaped;
    return escaped ? "|" : " |";
});
console.log(fromRegex);
