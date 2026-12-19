interface FormatOptions {
    tabSize?: number;
}

interface Config {
    formattingOptions?: FormatOptions;
}

function copy(config: Config): number {
    return ({ ...config.formattingOptions }).tabSize ?? 9;
}

const source: FormatOptions = { tabSize: 2 };
const config: Config = { formattingOptions: source };
delete source.tabSize;
console.log(copy(config));
