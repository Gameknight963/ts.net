export {};

const project = (value: number, index: number): number => value * 2 + index;
const indexOnly = (_value: number, index: number): number => index;
const identity = (value: number, _index: number): number => value;
const numbers = [3, 5, 7];
console.log(numbers.map(project).join(','), numbers.map(indexOnly).join(','));

const special = [-0, NaN, Infinity, -Infinity].map(identity);
console.log(Object.is(special[0], -0), Number.isNaN(special[1]), special[2], special[3]);
const missingElement = [1, undefined as unknown as number, 3].map(identity);
console.log(missingElement.join(','), Object.hasOwn(missingElement, '1'));

const optionalIndex = (value: number, index?: number): number => index === undefined ? value - 100 : value + index;
console.log(numbers.map(optionalIndex).join(','), optionalIndex(3), Reflect.apply(optionalIndex, undefined, [5]));
const optionalResult = (value: number, index: number): number | undefined => index === 1 ? undefined : value + index;
const partial = numbers.map(optionalResult);
console.log(partial.join(','), Object.hasOwn(partial, '1'));

const sparse = [1, 2, 3];
Reflect.deleteProperty(sparse, '1');
const sparseMapped = sparse.map(project);
console.log(sparseMapped.join(','), Object.hasOwn(sparseMapped, '1'));

const source = [4, 5, 6];
const mutate = (value: number, index: number): number => {
    if (index === 0) source.length = 1;
    return value * 2 + index;
};
const changed = source.map(mutate);
console.log(changed.join(','), changed.length, Object.hasOwn(changed, '1'));
console.log(numbers.reduce(project, 0));
