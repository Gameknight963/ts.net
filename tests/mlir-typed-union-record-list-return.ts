interface SpaceToken {
  type: "space";
  raw: string;
}

interface TextToken {
  type: "text";
  raw: string;
  text: string;
}

interface GenericToken {
  [key: string]: any;
  type: string;
  raw: string;
}

type Token = SpaceToken | TextToken | GenericToken;

function makeTokens(): Token[] {
  return [
    { type: "space", raw: "\n\na" },
    { type: "text", raw: "ordinary", text: "ordinary" },
    { type: "space", raw: "x" },
  ];
}

const tokens = makeTokens();
const spacers = tokens.filter((token: Token): boolean => token.type === "space");
console.log(spacers.length > 0 && spacers.some((token: Token): boolean => token.raw.length > 1));
console.log(makeTokens().filter((token: Token): boolean => token.type === "space").length);
