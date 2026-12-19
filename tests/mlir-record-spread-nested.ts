interface FormatOptions {
    tabSize?: number;
    keepLines?: boolean;
}

interface Config {
    formattingOptions?: FormatOptions;
}

function readTabSize(options: FormatOptions): number {
    return options.tabSize ?? 9;
}

function copy(config: Config): number {
    return readTabSize({ ...config.formattingOptions, keepLines: false });
}

console.log(copy({ formattingOptions: { tabSize: 2 } }));
console.log(copy({}));

function unrelated(value: { formattingOptions: { label: string } }): string {
    return value.formattingOptions.label;
}
console.log(unrelated({ formattingOptions: { label: 'unchanged' } }));
