export {};

function score(rule: RegExp, input: string): number {
    const match = rule.exec(input);
    if (match && match[0].length > 0) return match[0].length * 10 + match.index;
    return -1;
}

function capture(rule: RegExp, input: string): string | undefined {
    const match = rule.exec(input);
    if (match === null) return undefined;
    return match[2];
}

function escapeMatch(rule: RegExp, input: string): RegExpExecArray | null {
    return rule.exec(input);
}

const global = /a+/g;
console.log(score(global, 'xaaa'), global.lastIndex, score(global, 'xaaa'), global.lastIndex);
console.log(capture(/(a)(b)?/, 'a') === undefined, capture(/(a)(b?)/, 'a') === '');
console.log(score(/𐐀/iu, 'x𐐨'));

let observed = '';
let value: string | undefined;
Object.defineProperty(Array.prototype, '2', {
    get(this: RegExpExecArray) { observed = `${this[0]}:${this.index}:${this.length}`; return 'inherited'; },
    configurable: true,
});
try { value = capture(/(a)/, 'xa'); }
finally { delete (Array.prototype as any)[2]; }
console.log(observed, value);

let calls = 0;
const custom = /z/;
custom.exec = function (_text: string): RegExpExecArray | null {
    calls += this === custom ? 1 : 100;
    const result = /b+/.exec('xxbbb')!;
    result.index = 7;
    return result;
};
console.log(score(custom, 'z'), calls, escapeMatch(custom, 'z')!.input);

const effects: string[] = [];
const getter = /z/;
getter.exec = () => {
    const list = /a/.exec('a')!;
    Object.defineProperty(list, '0', { get() { effects.push('capture'); return 'abc'; } });
    Object.defineProperty(list, 'index', { get() { effects.push('index'); return 4; } });
    return list;
};
console.log(score(getter, 'z'), effects.join(','));
function delayed(rule: RegExp, input: string, effect: () => void): number {
    const match = rule.exec(input);
    if (!match) return -1;
    const text = match[0];
    effect();
    return text.length;
}
effects.length = 0;
console.log(delayed(getter, 'z', () => { effects.push('between'); }), effects.join(','));
const convertedIndex = /a/g;
(convertedIndex as any).lastIndex = { valueOf() { effects.push('lastIndex'); return 1; } };
console.log(score(convertedIndex, 'xa'), convertedIndex.lastIndex, effects[effects.length - 1]);

function either(a: RegExp, b: RegExp, text: string): string | undefined {
    const found = a.exec(text) ?? b.exec(text);
    return found === null ? undefined : found[0];
}
console.log(either(/z/, /a+/, 'xaaa'), either(/x/, /a+/, 'xaaa'), either(/y/, /z/, 'xaaa'), either(/y/, getter, 'z'));
