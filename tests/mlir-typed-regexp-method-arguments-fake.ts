export {};

function preview(initial: string) {
    const previewer = {
        replace: (find: string, value: string | RegExp): string =>
            initial.replace(find, typeof value === "string" ? value : value.source),
    };
    return previewer;
}

const editor = preview("item");
console.log(editor.replace("item", "literal"));
console.log(editor.replace("item", /real/));
const fake = { source: "fake" } as unknown as RegExp;
console.log(editor.replace("item", fake));
