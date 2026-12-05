export {};

const results: unknown[] = [];
const text: any = 'abcdef';
const stringPrototype: any = String.prototype;
const stringSlice = Object.getOwnPropertyDescriptor(stringPrototype, 'slice')!;
const stringParent = Object.getPrototypeOf(stringPrototype);
const regex: any = /a/;
const regexPrototype: any = RegExp.prototype;
const regexExec = Object.getOwnPropertyDescriptor(regexPrototype, 'exec')!;
const regexTest = Object.getOwnPropertyDescriptor(regexPrototype, 'test')!;

results.push(text['slice'](1, 3), text['charAt'](2));
results.push(regex['exec']('ba')[0], regex['test']('z'));

regex.exec = (_: string) => ['own'];
results.push(regex['exec']('ba')[0]);
Reflect.deleteProperty(regex, 'exec');

const custom = Object.create(regexPrototype);
custom.exec = (_: string) => ['custom'];
Object.setPrototypeOf(regex, custom);
results.push(regex['exec']('ba')[0]);
Object.setPrototypeOf(regex, regexPrototype);

let proxyReads = 0;
const proxy: any = new Proxy(regex, {
    get(_target, key) {
        if (key === 'exec') {
            ++proxyReads;
            return (_: string) => ['proxy'];
        }
        return undefined;
    }
});
results.push(proxy['exec']('a')[0], proxyReads);

regexPrototype.exec = (_: string) => ['prototype'];
results.push(regex['exec']('a')[0]);
Object.defineProperty(regexPrototype, 'exec', regexExec);
let regexpReads = 0;
Object.defineProperty(regexPrototype, 'test', {
    configurable: true,
    get(this: unknown) {
        ++regexpReads;
        return () => this === regex;
    }
});
results.push(regex['test']('x'), regexpReads);
Object.defineProperty(regexPrototype, 'test', regexTest);

stringPrototype.slice = (_: number, _end: number) => 'assigned';
results.push(text['slice'](1, 3));
let stringReads = 0;
Object.defineProperty(stringPrototype, 'slice', {
    configurable: true,
    get() {
        ++stringReads;
        return (_: number, _end: number) => 'getter';
    }
});
results.push(text['slice'](1, 3), stringReads);

const parent = Object.create(stringParent);
Object.defineProperty(parent, 'slice', {
    get() {
        ++stringReads;
        return (_: number, _end: number) => 'inherited';
    }
});
Reflect.deleteProperty(stringPrototype, 'slice');
Object.setPrototypeOf(stringPrototype, parent);
results.push(text['slice'](1, 3), stringReads);
Object.setPrototypeOf(stringPrototype, stringParent);
Object.defineProperty(stringPrototype, 'slice', stringSlice);
results.push(text['slice'](1, 3), regex['exec']('ba')[0]);
console.log(JSON.stringify(results));
