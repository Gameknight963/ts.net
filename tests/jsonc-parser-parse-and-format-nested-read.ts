import { format, parseTree } from "../artifacts/applications/jsonc-parser/src/main.js";

const source = '{"count":1}';
const tree = parseTree(source);
const edits = format(source, undefined, { tabSize: 2, insertSpaces: true });
console.log(tree?.type, tree?.children?.length, edits.length);
