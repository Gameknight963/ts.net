export {};

type Token =
    | { kind: "space"; raw: string }
    | { kind: "text"; raw: string; text: string }
    | { kind: "heading"; raw: string; depth: number; slug?: string };

const anyLetter = /a/g;

function hasSpaceWithLetter(): boolean {
    const tokens: Token[] = [
        { kind: "space", raw: "a" },
        { kind: "text", raw: "a", text: "paragraph" },
        { kind: "heading", raw: "a", depth: 1 },
    ];
    const spaces = tokens.filter((token: Token): boolean => token.kind === "space");
    return spaces.length > 0 && spaces.some((token: Token): boolean => anyLetter.test(token.raw));
}

console.log(hasSpaceWithLetter(), anyLetter.lastIndex);
console.log(hasSpaceWithLetter(), anyLetter.lastIndex);
