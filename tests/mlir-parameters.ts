export {};
function side(): number { console.log("default"); return 10; }
function numeric(value: number = side()): number { value++; return value; }
console.log(numeric()); console.log(numeric(undefined)); console.log(numeric(0));
console.log(numeric(-0)); console.log(numeric(NaN));
function before(value=1, required:number): number { return value+required; }
console.log(before(undefined, 4)); console.log(before(2, 4));
function earlier(a=1, b=(a+=2), c=a): number { return a+b+c; }
console.log(earlier()); console.log(earlier(5, 7));
function optional(value?: number): number | undefined { return value; }
console.log(optional()); console.log(optional(0)); console.log(optional(-0)); console.log(optional(NaN));
function mutable(value?: number): number { value=7; return value; }
console.log(mutable());
function boolean(value=false): boolean { value=!value; return value; }
console.log(boolean()); console.log(boolean(false)); console.log(boolean(true));
function optionalBool(value?: boolean): boolean | undefined { return value; }
console.log(optionalBool()); console.log(optionalBool(false));
function anyDefault(value:any=9):any{return value;}
console.log(anyDefault()); console.log(anyDefault(undefined)); console.log(anyDefault(null));
console.log(anyDefault(false)); console.log(anyDefault(0)); console.log(anyDefault(""));
function empty():number|undefined {console.log("empty default");return undefined;}
function missing(value:number|undefined=empty()):number|undefined{return value;}
console.log(missing()); console.log(missing(2));
function laterMissing(a:number|undefined=empty(), b=a):number|undefined{return b;}
console.log(laterMissing());
function dependent(values:number[], value=values[0]):number|undefined{return value;}
console.log(dependent([])); console.log(dependent([3])); console.log(dependent([3], 0));
function rest(...values:number[]):number[]{return values;}
const first=rest(); const second=rest();
console.log(first===second); first.push(9); console.log(second.length);
console.log(rest(1,2,3).join(","));
const source=[1,2]; const copied=rest(...source); copied[0]=7;
console.log(source[0]); console.log(copied.join(","));
function prefix(first:number,...tail:number[]):number[]{tail.push(first);return tail;}
console.log(prefix(7,...source).join(",")); console.log(source.join(","));
function change(...values:number[]):number[]{values=[8];return values;}
console.log(change(1,2).join(","));
function mutate(values:number[]):number {console.log("mutate");values[0]=9;return 5;}
console.log(rest(...source,mutate(source)).join(",")); console.log(source.join(","));
source[0]=1;
console.log(rest(...source,mutate(source),...source).join(","));
function combined(first=1,...tail:number[]):number{return first+tail.length;}
console.log(combined()); console.log(combined(undefined,3,4));
const tuple:[number,number]=[4,5];
console.log(before(...tuple)); console.log(combined(...tuple));
function defaultsArray(values:number[]=[]):number[]{values.push(1);return values;}
const a=defaultsArray(); const b=defaultsArray();
console.log(a===b); console.log(a.join(",")); console.log(b.join(","));
const sparse:[number?]=[]; sparse.length=1;
function sparseRest(...values:(number|undefined)[]):(number|undefined)[]{return values;}
console.log(combined(...sparse));
const spreadHoles=sparseRest(...sparse);
console.log(spreadHoles.length); console.log(0 in spreadHoles); console.log(spreadHoles[0]);
