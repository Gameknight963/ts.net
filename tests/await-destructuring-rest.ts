export {};
async function inspect(source:any):Promise<string> {
    const [first=await Promise.resolve(0),...rest]:number[]=source;
    return first+':'+rest.join(',');
}
let effects='';let index=0;
const iterator:any={};iterator[Symbol.iterator]=()=>iterator;
iterator.return=()=>{effects+='R';return {done:true};};
async function main():Promise<void> {
    const numbers=[1,2,3];let sets=0;let result:Promise<string>;
    Object.defineProperty(Array.prototype,'0',{configurable:true,set:(value:any)=>{sets++;}});
    try{result=inspect(numbers);}finally{Reflect.deleteProperty(Array.prototype,'0');}
    console.log(await result,sets);
    for(const failure of ['next','done','value']) {
        index=0;effects='';
        iterator.next=()=>{
            if(index++===0)return {done:false,value:1};
            if(failure==='next'){effects+='N';throw 'next';}
            if(failure==='done')return {get done():boolean{effects+='D';throw 'done';}};
            return {done:false,get value():number{effects+='V';throw 'value';}};
        };
        try{console.log(await inspect(iterator));}catch(error){console.log(error,effects);}
    }
}
main();
