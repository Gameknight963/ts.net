interface FormatOptions {
    tabSize?: number;
}

interface Config {
    formattingOptions?: FormatOptions;
}

function copy(config: Config): number {
    return ({ ...config.formattingOptions }).tabSize ?? 9;
}

let reads = 0;
const source: FormatOptions = { tabSize: 2 };
const config: Config = { formattingOptions: source };
Object.defineProperty(source, 'tabSize', {
    enumerable: true,
    get() { reads++; return 7; },
});
console.log(copy(config));
console.log(reads);
