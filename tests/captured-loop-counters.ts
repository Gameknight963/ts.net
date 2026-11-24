const basic: (() => number)[] = [];
for (let i = 0; i < 5; i++) basic.push(() => i);
console.log('basic', basic.map(read => read()).join(','));
const nested: (() => number)[] = [];
for (let i = 2; i < 6; ++i) {
    function outer() {return () => i;}
    nested.push(outer());
}
console.log('nested', nested.map(read => read()).join(','));
const shared: (() => number)[] = [];
for (var sharedIndex = 0; sharedIndex < 3; sharedIndex++) shared.push(() => sharedIndex);
console.log('var', shared.map(read => read()).join(','));
const mutable: (() => number)[] = [];
for (let i = 0; i < 4; i++) {
    mutable.push(() => i);
    i += 0.5;
}
console.log('mutable', mutable.map(read => read()).join(','));
const writeLater: (() => number)[] = [];
const mutate: (() => void)[] = [];
for (let i = 0; i < 3; i++) {
    writeLater.push(() => i);
    mutate.push(() => {i += 0.25;});
}
mutate[1]!();
console.log('later write', writeLater.map(read => read()).join(','));
const fractional: (() => number)[] = [];
for (let i = 0.5; i < 3.5; i++) fractional.push(() => i);
console.log('fractional', fractional.map(read => read()).join(','));
const negativeZero: (() => number)[] = [];
for (let i = -0; i < 1; i++) negativeZero.push(() => i);
console.log('negative zero', Object.is(negativeZero[0]!(), -0));
const edge: (() => number)[] = [];
for (let i = 2147483646; i < 2147483647; i++) edge.push(() => i);
console.log('edge', edge.map(read => read()).join(','));
const wide: (() => number)[] = [];
for (let i = 2147483646; i < 2147483648; i++) wide.push(() => i);
console.log('wide', wide.map(read => read()).join(','));
const destructured: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
    destructured.push(() => i);
    if (i === 0) [i] = [1.5];
}
console.log('destructuring', destructured.map(read => read()).join(','));
const reassigned: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
    reassigned.push(() => i);
    for (i of [1.5, 2.5]) {}
}
console.log('iteration write', reassigned.map(read => read()).join(','));
const missing: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
    missing.push(() => i);
    i = undefined!;
}
console.log('undefined', missing.map(read => String(read())).join(','));
const control: (() => number)[] = [];
for (let i = 0; i < 10; i++) {
    if (i === 1) continue;
    control.push(() => i);
    if (i === 4) break;
}
console.log('control', control.map(read => read()).join(','));
function contextual(seed: number): (() => number)[] {
    const result: (() => number)[] = [];
    for (let i = 0; i < 4; i++) result.push(() => seed + i);
    return result;
}
console.log('parent capture', contextual(20).map(read => read()).join(','));
const asserted: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
    asserted.push(() => i);
    (i as any) = 1.5;
    break;
}
console.log('asserted write', asserted[0]!());
async function asynchronous(): Promise<void> {
    const saved: (() => number)[] = [];
    for (let i = 0; i < 4; i++) {
        await Promise.resolve();
        saved.push(() => i);
    }
    console.log('async counters', saved.map(read => read()).join(','));
}
asynchronous();
const promises: Promise<number>[] = [];
for (let i = 0; i < 5; i++) promises.push(Promise.resolve(1).then(value => value + i));
Promise.all(promises).then(values => console.log('promises', values.join(',')));
