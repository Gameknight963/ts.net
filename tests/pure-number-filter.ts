export {};
function positive(value: number): boolean { return value > 0; }
function afterIndex(value: number, index: number): boolean { return value > index; }
console.log('ordinary', [-1, 0, 2, 4].filter(positive).join(','), [0, 2, 1, 4].filter(afterIndex).join(','));
console.log('special', [-0, NaN, Infinity, -Infinity, undefined as any].filter(positive).join(','));
const holes = [1, 2, 3];
delete holes[1];
console.log('holes', holes.filter(positive).join(','));
const source = [1, 2, 3];
Object.defineProperty(source, '1', {get() {source[2] = 30; return 20;}, configurable: true});
console.log('getter', source.filter(positive).join(','));
let threshold = 1;
const captured = (value: number): boolean => value > threshold;
console.log('capture', [1, 2, 3].filter(captured).join(','));
threshold = 2;
console.log('capture changed', [1, 2, 3].filter(captured).join(','));
const changed = [1, 2, 3];
console.log('effect', changed.filter(value => {changed.length = 1; return value > 0;}).join(','));
const tagged = [1, 2, 3].map(value => value * 2);
console.log('tagged', tagged.filter(afterIndex).join(','));
console.log('none', tagged.filter(value => value < 0).length);
console.log('empty', ([] as number[]).filter(positive).length);
const speciesSource = [1, 2, 3];
class Custom extends Array<number> {
    constructor(length: number) { super(length); speciesSource[1] = -20; }
}
(speciesSource as any).constructor = {[Symbol.species]: Custom};
const custom = speciesSource.filter(positive);
console.log('species', custom instanceof Custom, custom.join(','));
console.log('defaults', [1, undefined as any, 3].filter((value = 7) => value > 2).join(','));
