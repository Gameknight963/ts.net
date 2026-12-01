export {};
interface Token { type: string; raw: string; text: string }
function work(): number {
    const tokens: Token[] = [];
    for (let i = 0; i < 100000; i++)
        tokens.push({ type: i & 1 ? 'text' : 'strong', raw: 'source', text: 'body' });
    let total = 0;
    for (let i = 0; i < tokens.length; i++) {
        const token = tokens[i];
        total += token.type.length + token.raw.length + token.text.length;
    }
    return total;
}
console.log(work());
