export {};

export class TextFields {
    first = 'initial';
    second = 'initial';
    nullable = 'initial';
    missing = 'initial';
    last = 'initial';
    value = 7;
    constructor(first: string, second: string, nullable: string, missing: string, last: string) {
        this.first = first;
        this.second = second;
        this.nullable = nullable;
        this.missing = missing;
        this.last = last;
    }
}
export function create(): TextFields { return new TextFields('first', 'valid', 'nullable', 'missing', 'last'); }
export function inputs(first: string, second: string, nullable: string, missing: string, last: string): TextFields {
    return new TextFields(first, second, nullable, missing, last);
}
export function captured(first: string, second: string, third: string) {
    class Captured { first = first; second = second; third = third; }
    return new Captured();
}
class DefaultText {
    first: string;
    constructor(first: string = 'default') { this.first = first; }
}
export function defaults(first: string): DefaultText { return new DefaultText(first); }

for (const value of ['text', null, undefined]) {
    const object = inputs(value as any, 'valid', null as any, undefined as any, 'last');
    console.log('constructed', object.first === value, object.nullable === null, object.missing === undefined,
        Object.hasOwn(object, 'missing'), Object.keys(object).join(','), JSON.stringify(object));
    const closure = captured(value as any, null as any, undefined as any);
    console.log('captured', closure.first === value, closure.second === null, closure.third === undefined,
        Object.keys(closure).join(','));
    console.log('defaults', defaults(value as any).first);
}

for (const value of [0, false, {tag: 1}, [1, 2], new String('boxed'), Symbol.for('text'), 3n, () => 4]) {
    const object: any = create();
    object.first = value;
    console.log('incompatible', typeof object.first, object.first === value, object.second, object.value,
        Object.keys(object).join(','));
    object.first = 'recovered';
    console.log('recovery', object.first);
    delete object.first;
    console.log('deleted', Object.hasOwn(object, 'first'), object.first);
}

const proxyInput = new Proxy({tag: 'proxy'}, {});
const proxyField: any = create();
proxyField.first = proxyInput;
console.log('proxy value', proxyField.first === proxyInput, proxyField.first.tag);

const order: string[] = [];
function argument(value: string): string { order.push(value); return value; }
const ordered = new TextFields(argument('a'), argument('b'), argument('c'), argument('d'), argument('e'));
console.log('arguments', order.join(','), ordered.first, ordered.last);
Object.defineProperty(TextFields.prototype, 'first', {
    set() { throw new Error('inherited setter'); }, configurable: true
});
const own = create();
console.log('own field', own.first, Object.hasOwn(own, 'first'));
delete (TextFields.prototype as {first?: string}).first;
