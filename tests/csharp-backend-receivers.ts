export {};
function read(this:any,amount:number):number{return this.value+amount;}
console.log(read.call({value:4},2),read.length);
function capture(this:any){return()=>this.value;}
const reader=capture.call({value:9});console.log(reader(),reader.call({value:1}));
function args(){return()=>arguments.length;}
console.log((args as any)(1,2,3)());
function argValue(){return()=>arguments[0];}
console.log((argValue as any)(7)());
function constructor(this:any,value:number):void{this.value=value;}
const Constructor:any=constructor;
const instance=new Constructor(6);
console.log(instance.value,Object.getPrototypeOf(instance)===Constructor.prototype);
