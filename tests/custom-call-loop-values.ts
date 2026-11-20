const counter={base:1,read(value:number):number{return this.base+value;}};
const borrowed=counter.read;
const other={base:2};
Object.defineProperty(borrowed,"call",{value:function(target:any,value:number):number{return target.base+value;},configurable:true});
function invoke(target:{read(value:number):number},value:number):number{return borrowed.call(other as any,value);}
function work():number{let total=0;for(let i=0;i<100000;i++)total+=invoke(counter,i);return total;}console.log(work());
Object.defineProperty(borrowed,"call",{value:function():number{return 7;},configurable:true});
console.log(work());
Object.defineProperty(borrowed,"call",{value:function(target:any):number{return target.base;},configurable:true});
console.log(work());
