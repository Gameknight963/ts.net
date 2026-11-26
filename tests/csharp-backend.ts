export {};
function missing(): any {}
function defaults(a = 3, b = a + 2): number {return a * 10 + b;}
function hoisted(flag: boolean): void {
    console.log('before', value);
    if (flag) {var value: number | undefined = 7;}
    var value: number | undefined;
    console.log('after', value);
}
console.log(missing() === undefined, defaults(), defaults(undefined, 9), defaults(4));
hoisted(false); hoisted(true);
function coerce(value: any): number {return +value;}
console.log(-1 >>> 0, -1 >>> 1, +'12', +true, coerce(null), (-1) ** Infinity);
console.log('b' > 'a', 'a' <= 'b', 'b' >= 'b', 'a' < 'b');
console.log('\uD800'.charCodeAt(0), '\uDC00'.charCodeAt(0), 0xff, 1e999);
const holes: (number|undefined)[] = [,,3];
console.log(holes.length, Object.keys(holes).join(','), holes.join(':'));
const values: number[] = [1,2,3];
console.log(values[1] = 7, values.join(','));
let count = 0;
function next(): number {count++;return 5;}
console.log(false && next(), true || next(), count, missing() ?? next(), count);
function sum(limit: number): number {
    let result = 0;
    for (let i = 0; i < limit; i++) {
        if (i === 2) continue;
        if (i === 7) break;
        result += i;
    }
    return result;
}
console.log(sum(10));
function cleanup(mode: number): number {
    try {
        if(mode===0)return 3;
        if(mode===1)throw 'thrown';
        throw new Error('error');
    } catch(error) {
        console.log('caught', typeof error);
        return 4;
    } finally {console.log('finally', mode);}
}
console.log(cleanup(0),cleanup(1),cleanup(2));
function choose(value: string): number {
    let result=0;
    switch(value) {
        case 'first': result=1;
        case 'second': result+=2;break;
        default: result=10;
        case 'last': result+=4;
    }
    return result;
}
console.log(choose('first'),choose('second'),choose('other'),choose('last'));
function length(a: number, b = 1, c = 2): number {return a+b+c;}
const named = (value: number): number => value + 1;
console.log(length.length,named.name,named.length,named(4));
const sharedCallbacks:(()=>number)[]=[];
for(var shared=0;shared<3;shared++)sharedCallbacks.push(()=>shared);
console.log(sharedCallbacks[0](),sharedCallbacks[1](),sharedCallbacks[2]());
console.log([1,2,3].map(value=>value+1).join(','));
const identity=(value:number):number=>value;
let callbackSum=0;
for(let i=0;i<3;i++)callbackSum+=identity(i);
console.log(callbackSum);
