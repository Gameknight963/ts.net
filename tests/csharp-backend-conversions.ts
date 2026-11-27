export {};
interface Point{x:number;y?:number;}
let reads=0;const source:any={get x(){reads++;return 3;}};const raw:unknown=source;
const point=raw as Point;console.log('identity',point===source,reads);console.log('read',point.x,reads);
const inherited:unknown=Object.create({x:4});console.log('inherited',(inherited as Point).x);
const optional:unknown={};console.log('optional',(optional as {value?:number}).value);
const text:unknown='hello';const view=text as {length:number};console.log('primitive',view===text,view.length);
const empty:unknown=5;console.log('empty',(empty as {})===empty);
const nullish:unknown=null;const missing:unknown=undefined;console.log('nullish',(nullish as Point)===null,(missing as Point)===undefined);
function identity<T>(value:T):T{return value;}
console.log('generics',identity(6),identity(true),identity('text'),identity({x:7}).x,identity([8])[0]);
function selected(flag:boolean):Point{try{return {x:9};}finally{if(flag)return {x:10};}}
console.log('finally',selected(false).x,selected(true).x);
const observed:any={};let next=0;
Object.defineProperty(observed,'item',{set(value:number){next=value;},get(){throw 'loop read getter';},configurable:true});
for(observed.item of [11,12])console.log('loop',next);
for(observed.key in {a:1,b:2})console.log('for in',observed.key);
function acceptProto(value:{__proto__:null;x:number}):number{return value.x;}
function returnProto():{__proto__:null;x:number}{return {__proto__:null,x:14};}
console.log('literal types',acceptProto({__proto__:null,x:13}),returnProto().x);
async function awaitedLiteral():Promise<number>{const value:{__proto__:null;x:number}={__proto__:null,x:await 15};return value.x;}
awaitedLiteral().then(value=>console.log('awaited literal',value));
const originalArray=[16,17];const {0:discard,...restArray}=originalArray;
function readRest(value:typeof restArray):number{return value[1];}
const callback:(value:typeof restArray)=>number=readRest;
console.log('rest escape',readRest(restArray),callback(restArray));
const protoLiteral={__proto__:null,x:18};const protoCallback=(value:typeof protoLiteral)=>value.x;
console.log('literal escape',protoCallback(protoLiteral));
let traps=0;const proxy:unknown=new Proxy(protoLiteral,{has(){traps++;return false;}});
const proxyView=proxy as typeof protoLiteral;console.log('proxy origin',proxyView.x,traps);
async function awaitRest():Promise<number>{const {0:first=await 0,...rest}=[undefined,19];const read=(value:typeof rest)=>value[1];return read(rest)!;}
awaitRest().then(value=>console.log('rest awaited escape',value));
