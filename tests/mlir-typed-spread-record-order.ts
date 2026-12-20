type Options = { tabSize: number; keepLines?: boolean };

function prepare(options: Options): Options {
    return { ...options, keepLines: false };
}

const result = prepare({ tabSize: 2, keepLines: true });
console.log(result.tabSize, result.keepLines);
