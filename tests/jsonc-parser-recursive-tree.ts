import { parseTree, type Node } from "../artifacts/applications/jsonc-parser/src/main.js";

function countNodes(node: Node): number {
    let count = 1;
    if (node.children) {
        for (const child of node.children) count += countNodes(child);
    }
    return count;
}

const root = parseTree('{"items":[{"id":2},{"id":7}],"ok":true}');
if (root === undefined) {
    console.log("missing");
} else {
    console.log(countNodes(root));
}

const empty = parseTree("");
console.log(empty === undefined, empty === undefined ? 0 : countNodes(empty));
