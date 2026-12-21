type Options = { onToken: (text: string) => boolean };

function hasText(text: string): boolean {
    return text.length > 0;
}

const options: Options = { onToken: hasText };
const saved = hasText;
console.log(saved("value"), options.onToken(""));
