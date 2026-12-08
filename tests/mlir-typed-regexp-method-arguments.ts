export {};

function observe(label: string, text: string): string {
    console.log(label);
    return text;
}

function pattern(label: string): RegExp {
    console.log(label);
    return /title/g;
}

function edit(initial: string) {
    let source: string = initial;
    const editor = {
        replace: (find: string, value: string | RegExp) => {
            if (typeof value === "string") {
                source = source.replace(find, value);
            } else {
                source = source.replace(find, value.source);
                value.lastIndex = 1;
            }
            return editor;
        },
        getRegex: (): RegExp => new RegExp(source),
    };
    return editor;
}

function preview(initial: string) {
    const previewer = {
        replace: (find: string, value: string | RegExp): string =>
            initial.replace(find, typeof value === "string" ? value : value.source),
    };
    return previewer;
}

const alias = edit(observe("receiver", "^name")).replace(observe("find", "name"), pattern("value"));
console.log(alias.getRegex().test("title"));
const shared = /heading/g;
console.log(alias.replace("title", shared).replace("heading", "label").getRegex().test("label"));
console.log(shared.lastIndex);
console.log(preview("item").replace("item", shared));
console.log(preview("item").replace("item", "text"));
