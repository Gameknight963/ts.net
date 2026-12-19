import { parseTree } from "../artifacts/applications/jsonc-parser/src/main.js";

const root = parseTree('42');
try {
    console.log(root?.children!.length);
} catch (error) {
    console.log(error instanceof TypeError);
}
