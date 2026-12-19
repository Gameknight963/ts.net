import { createScanner } from "../artifacts/applications/jsonc-parser/src/main.js";

function makeReader(text: string): () => number {
    const scanner = createScanner(text, true);
    return (): number => scanner.scan() + scanner.getPosition();
}

const first = makeReader("a");
const second = makeReader("bc");
console.log(first(), first(), second(), first(), second());
