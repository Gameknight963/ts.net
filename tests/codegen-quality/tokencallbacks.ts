export {};
interface Token {readonly kind: string; readonly raw: string;}
const tokens: Token[] = [
    {kind: 'space', raw: ' '},
    {kind: 'text', raw: 'word'},
    {kind: 'strong', raw: '**x**'},
    {kind: 'text', raw: 'hello'}
];
const select = (token: Token): Token | undefined => token.kind === 'space' ? undefined : token;
function invoke(callback: (token: Token) => Token | undefined, token: Token): Token | undefined {
    return callback(token);
}
function work(): number {
    let total = 0;
    for (let i = 0; i < 100000; i++) {
        const token = tokens[i & 3];
        const selected = invoke(select, token);
        if (selected !== undefined) {
            if (selected !== token) throw new Error('Callback changed token identity');
            total += selected.raw.length;
        }
    }
    return total;
}
console.log(work());
