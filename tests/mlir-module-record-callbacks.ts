type Options = { onToken: (text: string) => boolean };

function hasText(text: string): boolean {
    return text.length > 0;
}

function hasNoText(text: string): boolean {
    return text.length === 0;
}

const options: Options = { onToken: hasText };

function check(text: string): boolean {
    return options.onToken(text);
}

console.log(check("value"), check(""));
options.onToken = hasNoText;
console.log(check("value"), check(""));
