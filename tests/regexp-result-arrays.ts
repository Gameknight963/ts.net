export {};

const regex = /(?<first>a)(b)?/dg;
const first = regex.exec('xa')!;
console.log('capture', first.length, first[0], first[1], first[2] === undefined,
    Object.hasOwn(first, '2'), first.index, first.input, first.groups!.first, regex.lastIndex);
console.log('keys', Object.keys(first).join(','));
console.log('index descriptor', JSON.stringify(Object.getOwnPropertyDescriptor(first, 'index')),
    Object.getPrototypeOf(first.groups!) === null);
console.log('descriptor', JSON.stringify(Object.getOwnPropertyDescriptor(first, '2')));
console.log('indices', JSON.stringify(first.indices), first.indices!.groups!.first === first.indices![1],
    Object.hasOwn(first.indices!, '2'), first.indices![2] === undefined);
first[0] = 'changed';
first.push('extra');
first.indices![1]![0] = 99;
regex.lastIndex = 0;
const second = regex.exec('xab')!;
console.log('fresh', first !== second, first.indices !== second.indices,
    second.join('|'), second.length, JSON.stringify(second.indices), regex.lastIndex,
    first.indices!.groups!.first![0]);
console.log('failed', regex.exec('xab') === null, regex.lastIndex);
console.log('zero groups', /x/.exec('xx')!.length, /x/.exec('xx')!.join('|'));
const many = /(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)(l)(m)(n)(o)(p)(q)/.exec('abcdefghijklmnopq')!;
console.log('many', many.length, many.join('|'));
console.log('empty', /()/d.exec('')!.length, JSON.stringify(/()/d.exec('')!.indices));
console.log('nonglobal', /a/.exec('a')!.index, /a/.exec('a')!.groups === undefined);
const sticky = /(a)?/dy;
sticky.lastIndex = 1;
const stickyResult = sticky.exec('xa')!;
console.log('sticky', stickyResult.index, sticky.lastIndex, stickyResult.length);
sticky.lastIndex = 3;
console.log('sticky fail', sticky.exec('xa') === null, sticky.lastIndex);
let writes = 0;
let inheritedResult: RegExpExecArray | null = null;
const inherited = {set(_value: unknown) {writes++;}, configurable: true};
Object.defineProperty(Array.prototype, '0', inherited);
Object.defineProperty(Array.prototype, 'index', inherited);
Object.defineProperty(Array.prototype, 'input', inherited);
Object.defineProperty(Array.prototype, 'groups', inherited);
try { inheritedResult = /a/.exec('a'); }
finally {
    delete (Array.prototype as any)[0];
    delete (Array.prototype as any).index;
    delete (Array.prototype as any).input;
    delete (Array.prototype as any).groups;
}
console.log('own creation', writes, inheritedResult![0], Object.hasOwn(inheritedResult!, '0'));
const unicode = /(?<letter>𐐀)/dui.exec('x𐐨')!;
console.log('unicode', unicode.groups!.letter, JSON.stringify(unicode.indices![1]));
