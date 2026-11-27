export {};
const events:string[]=[];
async function immediate():Promise<number>{events.push('A');await Promise.resolve();events.push('B');return 1;}
immediate().then(value=>events.push(String(value)));events.push('C');
queueMicrotask(()=>console.log(events.join('')));
async function scopes():Promise<number>{const read=()=>value;await 0;let value=2;await 0;return ++value+read();}
scopes().then(value=>console.log('scopes',value));
async function vars():Promise<any>{const read=()=>value;console.log('var',read());await 0;var value:any=4;return read();}
vars().then(value=>console.log('var set',value));
async function neverRead():Promise<number>{await 0;let unused=5;return 6;}
neverRead().then(value=>console.log('unused',value));
async function failure():Promise<number>{let value=1;try{await Promise.reject('bad');}catch(error){console.log('catch',error);value=7;}finally{await 0;console.log('finally',value);}return value;}
failure().then(value=>console.log('failure result',value));
async function loops():Promise<string>{const reads:(()=>number)[]=[];for(let i=0;i<3;i++){await 0;reads.push(()=>i);}return reads.map(read=>read()).join(',');}
loops().then(value=>console.log('loops',value));
async function pattern():Promise<number>{let x=0;[x=await Promise.resolve(8)]=[];const [y]=await Promise.resolve([9]);return x+y;}
pattern().then(value=>console.log('pattern',value));
class Receiver{value=10;async run(add:number):Promise<number>{await 0;return this.value+arguments[0]+add;}}
new Receiver().run(2).then(value=>console.log('receiver',value));
let callEvents='';const holder:any={value:11,method(value:number){callEvents+='M';return this.value+value;}};
async function saved():Promise<number>{return holder.method(await Promise.resolve(3));}
saved().then(value=>console.log('saved',value,callEvents));
async function outer():Promise<string>{let value=0;const a=async()=>{await 0;return ++value;};return (await a())+','+(await a());}
outer().then(value=>console.log('nested',value));
async function each():Promise<number>{let result=0;for await(const value of [1,2,3]){result+=value;if(value==2)break;}return result;}
each().then(value=>console.log('for await',value));
function* sequence():Generator<number,string,number>{try{const value=yield 1;yield value;return 'end';}finally{console.log('closed');}}
const gen=sequence();console.log(JSON.stringify(gen.next()),JSON.stringify(gen.next(12)),JSON.stringify(gen.return('stop')));
async function* asyncSequence():AsyncGenerator<number,string,unknown>{yield 13;await 0;yield 14;return 'done';}
async function drain():Promise<void>{for await(const value of asyncSequence())console.log('async yield',value);}
drain();
// @ts-expect-error Intentional read before initialization.
async function beforeRead():Promise<void>{try{console.log(late);}catch{console.log('before TDZ');}await 0;let late=18;}
beforeRead();
function finallyValue():number{try{try{return 1;}finally{return 2;}}catch{console.log('wrong catch');return 3;}finally{console.log('outer finally');}}
console.log('finally value',finallyValue());
function finallyThrow():number{try{try{throw 'first';}finally{return 4;}}finally{throw 'last';}}
try{finallyThrow();}catch(error){console.log('finally throw',error);}
function closeReturn():number{const it:any={};it[Symbol.iterator]=()=>it;it.next=()=>({value:1,done:false});it.return=()=>{throw 'close';};for(const item of it){try{}finally{return 7;}}return 0;}
try{console.log(closeReturn());}catch(error){console.log('close return',error);}
