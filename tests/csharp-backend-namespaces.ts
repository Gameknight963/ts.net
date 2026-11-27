export {};
namespace Values {
    export let [first,second=first!+1,...tail]=[1,undefined,3,4];
    export let {x:renamed=second+1,...rest}={x:undefined as number|undefined,y:5};
    export let {nested:[inner]}={nested:[6]};
    export function read(){return first!+second+renamed+inner;}
}
console.log(Values.first,Values.second,Values.tail.join(','),Values.renamed,Values.rest.y,Values.inner,Values.read());
Values.first=10;console.log(Values.read());
namespace Values {export let {z:later=first!+1}={} as {z?:number};}
console.log(Values.later);
let effects='';function key():string{effects+='K';return 'value';}function fallback():number{effects+='F';return 12;}
namespace Computed {export let {[key()]:value=fallback(),...rest}={value:undefined as number|undefined,other:13};}
console.log(Computed.value,(Computed.rest as any).other,effects);
