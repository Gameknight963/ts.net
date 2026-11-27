export let current=1;
export function read():number{return current;}
const observe=()=>current;
console.log('before',read(),observe());
await 0;current=2;
console.log('after',read(),observe());
async function factory(value:number):Promise<()=>number>{let result=()=>0;{let local=value;result=()=>++local;await 0;local++;}return result;}
const first=await factory(10),second=await factory(20);
console.log(first(),second(),first());
async function repeated():Promise<number>{var value=0;await 0;var value=3;const read=()=>value;await 0;return read();}
console.log('repeated var',await repeated());
