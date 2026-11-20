const counter={base:1,read(value:number):number{return this.base+value;}};
const borrowed=counter.read;
const other={base:2};
Object.defineProperty(borrowed,"apply",{value:function(target:{base:number},values:number[]):number{return target.base+values[0];}});
function invoke(target:{read(value:number):number},value:number):number{return borrowed.apply(other as any,[value]);}
function work():number{let total=0;for(let i=0;i<100000;i++)total+=invoke(counter,i);return total;}console.log(work());
