export {};
function make(): number[] { return [1, 2, 3]; }
function sum(values: number[]): number {
    let result = 0;
    for(let i=0;i<values.length;i++) result += values[i];
    return result;
}
const numbers = make();
console.log(sum(numbers)); console.log(numbers.length);
console.log(numbers[0]); console.log(numbers[99]); console.log(typeof numbers[99]);
numbers[1] += 4; console.log(numbers[1]);
console.log(numbers[0]++); console.log(++numbers[0]);
console.log(numbers[99]++); console.log(numbers[99]);
numbers.length = 3;
console.log(numbers.length); console.log(numbers.join(","));
console.log(numbers.push(7, 8)); console.log(numbers.pop()); console.log(numbers.join("|"));
console.log(numbers.slice(1).join(",")); console.log(numbers.at(-1));
const empty: number[] = [];
console.log(empty.pop()); console.log(typeof empty.pop());
const flags: boolean[] = [true, false];
console.log(flags[0]); console.log(flags[1]); console.log(flags[2]); console.log(typeof flags[2]);
console.log(flags[2] ?? true); console.log(flags[2] === undefined);
const texts: string[] = ["", "abc"];
console.log(texts[0]); console.log(texts[1]); console.log(texts[99]); console.log(typeof texts[99]);
console.log(texts[0].length); console.log(texts[1].length);
console.log(texts[99] ?? "fallback");
texts[0] += "!"; texts[8] += "!"; console.log(texts[0]); console.log(texts[8]);
console.log(texts[99] + 1); console.log(typeof (texts[99] + 1));
console.log(texts[99] + texts[100]); console.log(typeof (texts[99] + texts[100]));
console.log(texts[99] + texts[1]); console.log(texts[1] + texts[99]);
const result: any = texts[99] + 1;
console.log(result); console.log(typeof result); console.log(result === result);
console.log(+(texts[99]+1)); console.log((texts[99]+1)+"suffix");
console.log((texts[99]+1).length); console.log(typeof (texts[99]+1).length);
console.log((texts[99]+1)[0]); console.log((texts[99]+1).toString());
console.log((texts[99]+1) || "falsey");
console.log((texts[99]+texts[100]) && "unreachable");
console.log(result ?? "not nullish");
console.log(texts[0] < texts[99]); console.log(texts[0] <= texts[99]);
console.log(texts[99] > texts[0]); console.log(texts[99] >= texts[0]);
console.log(texts[99] === texts[100]); console.log(texts[99] === texts[0]);
const sparse: any[] = [, undefined, null, 4];
console.log(sparse.length); console.log(0 in sparse); console.log(1 in sparse);
console.log(sparse[0]); console.log(sparse[1]); console.log(sparse[2]);
const spread: any[] = [...sparse, ..."😀x", ...numbers];
console.log(spread.length); console.log(0 in spread); console.log(spread.join("|"));
const nested: number[][] = [[1], [2, 3]];
console.log(nested[1][0]); console.log(nested[1].length);
const alias = numbers;
alias[0] = 10; console.log(numbers[0]);
function receiver(value: any[]): any[] { console.log("receiver"); return value; }
function index(): number { console.log("key"); return 0; }
function rhs(): number { console.log("rhs"); return 5; }
receiver(numbers)[index()] = rhs();
console.log(numbers[0]);
receiver(numbers)[index()] += rhs();
console.log(numbers[0]);
const properties: any = [];
let key: any = ["a"];
properties[key] = (key[0] = "b", 1);
console.log(properties.a); console.log(properties.b);
properties.a = 10; properties.b = 20; key[0] = "a";
properties[key] += (key[0] = "b", 1);
console.log(properties.a); console.log(properties.b);
const undefinedKey: any = undefined;
properties[-0] = 1; properties[1.5] = 2; properties[undefinedKey] = 3;
console.log(properties[0]); console.log(properties[1.5]); console.log(properties[undefinedKey]);
const numericKeys: number[] = [];
properties[numericKeys[0]] = (numericKeys[0] = 1, 9);
console.log(properties[undefinedKey]); console.log(properties[1]); console.log(properties[0]);
const mixed: any[] = [1, true, "text", null, undefined];
console.log(mixed[0]); console.log(mixed[1]); console.log(mixed[2]); console.log(mixed[3]); console.log(mixed[4]);
console.log(typeof mixed[0]); console.log(typeof mixed[1]); console.log(typeof mixed[2]);
console.log(mixed[9]); console.log(mixed.join(","));
const captureMethod: any = [];
console.log(captureMethod.push((captureMethod.push=0, 3)));
console.log(captureMethod.length); console.log(captureMethod[0]); console.log(typeof captureMethod.push);
const captureJoin: any = [1, 2];
console.log(captureJoin.join((captureJoin.join = captureJoin.pop, "|")));
console.log(captureJoin.length);
console.log("abc"[1]); console.log("abc"[99]); console.log(typeof "abc"[99]);
console.log(""[99] + 1); console.log(typeof (""[99] + 1));
const emptyStrings: string[] = ["", ""];
if(emptyStrings[0]+emptyStrings[1]) console.log("wrong"); else console.log("empty concat");
emptyStrings[1] = "0";
if(emptyStrings[0]+emptyStrings[1]) console.log("nonempty concat"); else console.log("wrong");
console.log(texts[99]+flags[1]); console.log(texts[1]+flags[99]);
properties[texts[99]+1] = (texts[99]="now", 7);
console.log(properties.NaN); console.log(texts[99]);

const numericLiteral: number[] = [1, -0, NaN, undefined as any];
console.log('typed literal', Array.isArray(numericLiteral), Object.getPrototypeOf(numericLiteral) === Array.prototype,
    numericLiteral.constructor === Array, Object.is(numericLiteral[1], -0), Number.isNaN(numericLiteral[2]), 3 in numericLiteral);
const literalAlias: any[] = numericLiteral;
delete literalAlias[0];
literalAlias[33] = 'far';
literalAlias[1] = null;
console.log('typed literal aliases', literalAlias.length, 0 in literalAlias, Object.hasOwn(literalAlias, 3),
    literalAlias[33], literalAlias.slice(0, 4).join('|'), Object.keys(literalAlias).join(','));
console.log('typed literal clone', structuredClone(literalAlias)[33]);
let literalSetterCalls = 0;
let literalFirst = 0;
try {
    Object.defineProperty(Array.prototype, '0', {set() { literalSetterCalls++; }, configurable: true});
    const localNumeric: number[] = [27];
    literalFirst = localNumeric[0];
} finally { delete (Array.prototype as any)[0]; }
console.log('typed literal own write', literalFirst, literalSetterCalls);

function sumNumeric(input: number[], initial: number): number {
    const values = input;
    let sum = initial;
    for (let i = 0; i < values.length; i++) sum += values[i];
    return sum;
}
console.log('ordered number sum', sumNumeric([-1e16, 1], 1e16));
const numericHole: number[] = [2, 3];
delete numericHole[1];
console.log('number sum hole', Number.isNaN(sumNumeric(numericHole, 0)));
