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
    { type: "space", raw: "before" },
    { type: "text", raw: "ordinary", text: "ordinary" },
  ];
}

const tokens = makeTokens();
tokens[0].raw = "after";
console.log(tokens[0].raw);
