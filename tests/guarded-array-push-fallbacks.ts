export {};
function configured(count:number,setup:(source:any,copies:any[])=>void):number {
 const source={x:0,y:2};
 const copies:{x:number;y:number}[]=[];
 setup(source,copies);
 for(let i=0;i<count;i++) {
  source.x=i+7;
  const copy={...source};
  copy.y=i;
  copies.push(copy);
 }
 let total=0;for(const copy of copies)total+=copy.x+copy.y;return total;
}
console.log('configured',configured(3,()=>{}));
let calls=0;
console.log('own push',configured(3,(_,array)=>{array.push=function(this:any,value:any){calls++;return Array.prototype.push.call(this,value);};}),calls);
let reads=0;
console.log('own getter',configured(3,(_,array)=>{Object.defineProperty(array,'push',{get(){reads++;return Array.prototype.push;},configurable:true});}),reads);
let exposed:any;
try {configured(3,(source,array)=>{exposed=source;Object.defineProperty(array,'length',{writable:false});});}catch{console.log('readonly',exposed.x===7);}
try {configured(3,(source,array)=>{exposed=source;Object.preventExtensions(array);});}catch{console.log('nonextensible',exposed.x===7);}
console.log('nonempty',configured(3,(_,array)=>{array.push({x:3,y:4});}));
const prototype=Array.prototype;const originalPush=prototype.push;
let intercepted:any;let writes=0;
try {
 console.log('prototype index',configured(3,()=>{Object.defineProperty(prototype,'0',{get(){return intercepted;},set(value:any){writes++;intercepted=value;},configurable:true});}),writes);
}finally{delete (prototype as any)[0];prototype.length=0;}
let prototypeReads=0;
try {
 console.log('prototype getter',configured(3,(source)=>{exposed=source;Object.defineProperty(prototype,'push',{get(){prototypeReads++;source.x+=100;return originalPush;},configurable:true});}),prototypeReads,exposed.x);
}finally{Object.defineProperty(prototype,'push',{value:originalPush,writable:true,configurable:true});}
let effects=0;
function effect(value:number):number{effects++;return value;}
function callsInBody():number {
 const source={x:0,y:2};const copies:{x:number;y:number}[]=[];
 for(let i=0;i<3;i++){source.x=effect(i+7);const copy={...source};copy.y=i;copies.push(copy);}
 let total=0;for(const copy of copies)total+=copy.x+copy.y;return total;
}
console.log('calls in body',callsInBody(),effects);
let getterReads=0;let setterWrites=0;let stored=0;
console.log('source accessor',configured(3,(source)=>{Object.defineProperty(source,'x',{get(){getterReads++;return stored;},set(value:number){setterWrites++;stored=value;},enumerable:true,configurable:true});}),getterReads,setterWrites);
try {configured(3,(source)=>{exposed=source;Object.freeze(source);});}catch{console.log('frozen source',exposed.x===0);}
console.log('custom array prototype',configured(3,(_,array)=>{Object.setPrototypeOf(array,Object.create(Array.prototype));}));
try {configured(3,(source,array)=>{exposed=source;Object.setPrototypeOf(array,null);});}catch{console.log('null array prototype',exposed.x===7);}
let inheritedReads=0;
try {
 delete (prototype as any).push;
 Object.defineProperty(Object.prototype,'push',{get(){inheritedReads++;return originalPush;},configurable:true});
 console.log('inherited push getter',configured(3,()=>{}),inheritedReads);
}finally{delete (Object.prototype as any).push;Object.defineProperty(prototype,'push',{value:originalPush,writable:true,configurable:true});}

function appendCallbacks(count: number, prepare: (array: (() => number)[]) => void): (() => number)[] {
 const result: (() => number)[] = [];
 prepare(result);
 for (let i = 0; i < count; i++) result.push(() => i);
 return result;
}
console.log('callback append', appendCallbacks(2.5, () => {}).map(fn => fn()).join(','),
 appendCallbacks(NaN, () => {}).length, appendCallbacks(undefined as any, () => {}).length);
console.log('nonempty callback append', appendCallbacks(2, array => { array.push(() => 8); }).map(fn => fn()).join(','));
let appendReads = 0;
const callbackGetter = (array: (() => number)[]) => Object.defineProperty(array, 'push', {get() { appendReads++; return originalPush; }});
console.log('callback push getter', appendCallbacks(0, callbackGetter).length,
 appendCallbacks(3, callbackGetter).map(fn => fn()).join(','), appendReads);
try { appendCallbacks(1, array => { Object.defineProperty(array, 'length', {writable:false}); }); }
catch { console.log('callback readonly'); }

class AppendItem {
 value = 0;
 constructor(value: number) { this.value = value; }
}
function appendItems(count: number, prepare: (array: AppendItem[]) => void): AppendItem[] {
 const items: AppendItem[] = [];
 prepare(items);
 for (let i = 0; i < count; i++) items.push(new AppendItem(i * 2));
 return items;
}
const appended = appendItems(2.5, () => {});
console.log('class append', appended.map(item => item.value).join(','), appended[0] !== appended[1]);
let itemReads = 0;
const itemPushGetter = (array: AppendItem[]) => Object.defineProperty(array, 'push', {
 get() { itemReads++; return originalPush; }
});
console.log('class append getter', appendItems(0, itemPushGetter).length, appendItems(3, itemPushGetter).length, itemReads);
class EffectfulAppendItem {
 value = 0;
 constructor(value: number) {
  this.value = value;
  if (value === 0) Array.prototype.push = function(this: any[], ...args: any[]): number {
   intercepted = args[0];
   return originalPush.apply(this, args);
  };
 }
}
function appendEffectful(): EffectfulAppendItem[] {
 const items: EffectfulAppendItem[] = [];
 for (let i = 0; i < 2; i++) items.push(new EffectfulAppendItem(i));
 return items;
}
try { console.log('effectful append', appendEffectful().length, intercepted.value); }
finally { Array.prototype.push = originalPush; }

class StringAppendItem {
 name = '';
 constructor(name: string) {this.name = name;}
}
const constructorNames = ['first', 'second', 'third'];
let constructedStrings: StringAppendItem[] = [];
function buildStrings(count: number): StringAppendItem[] {
 constructedStrings = [];
 for (let i = 0; i < count; i++) constructedStrings.push(new StringAppendItem(constructorNames[i]));
 return constructedStrings;
}
console.log('string constructor append', buildStrings(2.5).map(item => item.name).join(','), buildStrings(0).length);
let constructorReads = 0;
Object.defineProperty(constructorNames, '1', {configurable: true, get() {
 constructorReads++;
 const firstName = constructedStrings[0].name;
 constructedStrings = [];
 return firstName + ' getter';
}});
console.log('string constructor getter', buildStrings(2).length, constructorReads, constructedStrings.length);
Object.defineProperty(constructorNames, '1', {configurable: true, writable: true, value: undefined});
console.log('string constructor missing argument', buildStrings(2)[1].name === undefined);
function lateStringAppend(count: number): void {
 for (let i = 0; i < count; i++) lateStringDestination.push(new StringAppendItem(constructorNames[i]));
}
lateStringAppend(0);
try {lateStringAppend(1);} catch (error) {console.log('string constructor destination tdz', error instanceof ReferenceError);}
let lateStringDestination: StringAppendItem[] = [];
lateStringAppend(1);
console.log('string constructor initialized destination', lateStringDestination[0].name);
