import { format, parseTree } from "../artifacts/applications/jsonc-parser/src/main.js";

const source = '{"count":1}';
const tree = parseTree(source);
const edits = format(source, undefined, { tabSize: 2, insertSpaces: true });
console.log(tree?.type, tree?.children?.length, edits.length);

const missing = parseTree('');
const scalar = parseTree('42');
const empty = parseTree('[]');
console.log(missing?.children?.length, scalar?.children?.length, empty?.children?.length);

let calls = 0;
function readTree() {
    calls++;
    return tree;
}
console.log(readTree()?.children?.length, calls);
