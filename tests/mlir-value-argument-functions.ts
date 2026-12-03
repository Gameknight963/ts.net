export {};
function identity(value: any): any {return value;}
function call(fn: (value: any) => any, value: any): any {return fn(value);}
for (const value of [undefined, null, {n: 1}, [2], () => 3, 'text', 4, false, 5n, Symbol('key')]) {
    console.log(typeof value, call(identity, value) === value);
}
console.log(Object.is(call(identity, -0), -0), Number.isNaN(call(identity, NaN)));
function numberResult(value: any): number | undefined {return value.number;}
function booleanResult(value: any): boolean {return value !== undefined;}
function stringResult(value: any): string {return typeof value;}
console.log(call(numberResult, {number: 7}), call(numberResult, {}) === undefined,
    call(booleanResult, undefined), call(booleanResult, null), call(stringResult, 17));
const dynamic: any = identity;
console.log(dynamic(), dynamic('first', 'extra'), dynamic(...['spread']), identity.name, identity.length);
function make(value: any) {return (next: any): any => {const previous = value; value = next; return previous;};}
const a = make({n: 1}), b = make({n: 2});
console.log(call(a, 3).n, call(a, 4), call(b, 5).n, a !== b);
function defaults(value: any = 'default'): any {return value;}
function rest(value: any, ...extra: any[]): any {return [value, extra.length];}
function pattern({value}: {value: any}): any {return value;}
console.log(call(defaults, undefined), (rest as any)(1, 2, 3).join(','), call(pattern, {value: 7}));
const retained: IArguments[] = [];
function capture(value: any): any {retained.push(arguments); arguments[0] = 'changed'; return value;}
console.log(call(capture, 'one'), call(capture, 'two'), retained[0] !== retained[1], retained[0][0], retained[1][0]);
const parent = {tag: 'parent', run(value: any): any {return this.tag + ':' + value;}};
const child = {__proto__: parent, tag: 'child', run(value: any): any {return super.run(value);}};
console.log(child.run(1), child.run.call({tag: 'call'}, 2), child.run.apply({tag: 'apply'}, [3]), call(child.run.bind({tag: 'bound'}), 4));
const proxy = new Proxy(identity, {apply(target, receiver, args) {return {value: Reflect.apply(target, receiver, args)};}});
console.log(call(proxy, 'proxy').value);
const Constructor: any = function(this: any, value: any): any {this.value = value; this.target = new.target;};
const instance = new Constructor('constructed');
console.log(instance.value, instance.target === Constructor, instance instanceof Constructor);
const events: string[] = [];
const holder = {get run() {events.push('get'); return identity;}};
function argument(): any {events.push('argument'); return 'value';}
console.log(holder.run(argument()), events.join(','));
function numeric(value: number): number {return value + 1;}
Promise.resolve(4).then(numeric).then(value => console.log('numeric continuation', value));
Promise.resolve(undefined as any).then(numeric).then(value => console.log('missing continuation', Number.isNaN(value)));
Promise.resolve({value: 8}).then(identity).then(value => console.log('value continuation', value.value));
Promise.resolve('retained').then(capture).then(value => console.log('arguments continuation', value, retained.length));
async function suspended(value: any): Promise<any> {await Promise.resolve(); return value;}
suspended('async').then(value => console.log('async', value));
function* generator(value: any): Generator<any> {yield value;}
console.log(generator('generator').next().value);

function forwardValue(callback: (value: any) => any, value: any, unused: any): any {
    return callback(value);
}
const fixedValueCallback = (value: any): any => value;
const valueEffects: number[] = [];
function markValue(tag: number, value: any): any {valueEffects.push(tag); return value;}
function forwardValues(values: any[]): number {
    let matched = 0;
    for (let i = 0; i < values.length; i++) {
        const value = values[i];
        const passed = forwardValue(fixedValueCallback, markValue(1, value), markValue(2, i));
        if (Object.is(passed, value)) matched++;
    }
    return matched;
}
console.log('forwarded values', forwardValues([{}, undefined, null, -0, NaN]), valueEffects.join(''));
let attemptedValueRead = 0;
function earlyValueForwarding(): any {
    let result: any;
    for (let i = 0; i < 1; i++)
        result = forwardValue(laterValueCallback, attemptedValueRead++, 0);
    return result;
}
try {earlyValueForwarding();} catch (error) {
    console.log('forwarded value tdz', error instanceof ReferenceError, attemptedValueRead);
}
const laterValueCallback = (value: any): any => value;
console.log('forwarded value initialized', earlyValueForwarding(), attemptedValueRead);
