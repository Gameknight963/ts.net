export {};
console.log();
const events: string[] = [];
function capture(this: any, ...values: any[]): IArguments {
    console.log('capture', this?.tag ?? 'free', values.join('|'), arguments.length);
    return arguments;
}
const call: any = capture;
const first = call(1, undefined, 3);
const second = call(4, 5);
console.log('retained', first !== second, first.length, first[0], Object.hasOwn(first, '1'), first[1], second[0]);
function value(label: string, result: any): any { events.push(label); return result; }
let chosen: any = capture;
const receiver = {tag: 'before', get method() { events.push('get'); return chosen; }};
function replace(): number { receiver.tag = 'after'; chosen = () => 'wrong'; events.push('replace'); return 9; }
receiver.method(value('left', 7), replace());
console.log('order', events.join(','));
events.length = 0;
const bad: any = 0;
try { bad(value('first', 1), value('second', 2)); } catch { console.log('bad target', events.join(',')); }
events.length = 0;
function fail(): never { events.push('throw'); throw new Error('stop'); }
try { call(value('before', 1), fail(), value('unreached', 3)); } catch { console.log('abrupt', events.join(',')); }
const nested = call(call(10, 11), call(12, 13));
console.log('nested', nested[0][0], nested[0][1], nested[1][0], nested[1][1], first[0]);
let previous: any;
const proxy: any = new Proxy(capture, {apply(target, self, values) {
    console.log('proxy', values !== previous, values.length, Object.hasOwn(values, '1'), values[1]);
    previous = values;
    return Reflect.apply(target, self, values);
}});
proxy(1, undefined); proxy(2, undefined);
call.call({tag: 'call'}, 3, 4);
call.apply({tag: 'apply'}, [5, 6]);
call.bind({tag: 'bound'}, 7)(8, 9);
const saved: any[] = [];
const Constructor: any = function(this: any, left: number, right: number) {
    saved.push(arguments); this.sum = left + right; console.log('construct', new.target === Constructor, arguments.length);
};
const a = new Constructor(1, 2), b = new Constructor(3, 4);
console.log('constructed', a.sum, b.sum, saved[0] !== saved[1], saved[0][0], saved[1][0]);
const wrapped: any = new Proxy(Constructor, {construct(target, values, newTarget) {
    console.log('construct proxy', values.length, Object.hasOwn(values, '1'), values[1]);
    return Reflect.construct(target, values, newTarget);
}});
new wrapped(1, undefined);
const spread = {[Symbol.iterator]: function*() { events.push('iterate'); yield 21; yield 22; }};
events.length = 0;
call(value('left spread', 20), ...spread, value('right spread', 23));
console.log('spread order', events.join(','));
console.log('array values', [1, undefined, 3].length, call(...[1, undefined, 3]).length);
const text: any = 'abcdef';
console.log('builtin methods', text.slice(1, 3), text.substring(2, 4), text.indexOf('d', 1));
events.length = 0;
const bound = {valueOf() { events.push('convert'); return 1; }};
text.slice(value('first arg', bound), value('second arg', 3));
console.log('builtin order', events.join(','));
class Base { constructor(public left: number, public right: number) {} }
class Child extends Base { constructor() { super(30, 31); } }
console.log('super fallback', new Child().right);
