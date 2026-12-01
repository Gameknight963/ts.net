export {};
const events: string[] = [];
const record: any = {label: 'value', '\u03bb': 7, '\uD800': 8};
console.log(record.label, record.λ, record['\uD800']);
const text: any = 'abc', array: any = ['first', 'second'];
array.label = 'array';
console.log(text.length, text.substring(1), text[0], text['\u0030'], array.label, array.length, array[0]);
const typed: any = new Uint8Array([3, 4]);
typed.label = 'typed';
console.log(typed.label, typed.length, typed[0], typed['-0'], typed['01']);
const inherited: any = Object.create({get label() {return (this as any).tag;}});
inherited.tag = 'receiver';
console.log(inherited.label);
const proxy: any = new Proxy(record, {get(target: any, key: any, receiver: any) {
    events.push(String(key));
    return Reflect.get(target, key, receiver);
}});
console.log(proxy.label, proxy?.label, events.join(','));
events.length = 0;
const method: any = {tag: 'method', get run() {
    events.push('get');
    return function(this: any, value: any) {events.push(this.tag); return value;};
}};
function argument(): any {events.push('argument'); return 9;}
console.log(method.run(argument()), events.join(','));
events.length = 0;
const missing: any = null;
console.log(missing?.run(argument()), events.length);
let keyReads = 0;
const key: any = {toString() {keyReads++; return keyReads === 1 ? 'first' : 'second';}};
const computed: any = {first: 2, second: 10};
computed[key] += 3;
console.log(keyReads, computed.first, computed.second);
const symbol = Symbol('field');
computed[symbol] = 12;
console.log(computed[symbol]);
for (const value of [null, undefined]) {
    try {console.log((value as any).label);} catch(error) {console.log(error instanceof TypeError);}
}
class Parent {get label(): any {return (this as any).tag;}}
class Child extends Parent {tag: any = 'child'; read(): any {return super.label;}}
console.log(new Child().read());
